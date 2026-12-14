using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Voltage.Tilesets;

namespace Voltage
{
	public partial class TilemapRenderer
	{
		/// <summary>A tile placed at a layer-local pixel position instead of a cell. Free tiles draw above the grid, in list order.</summary>
		public readonly struct FreeTile : IEquatable<FreeTile>
		{
			/// <summary>Top-left corner in layer-local pixels, before orientation.</summary>
			public readonly int X;
			public readonly int Y;
			public readonly int Tile;

			/// <summary>Same byte as a cell's orientation: quarter turns plus flip flags.</summary>
			public readonly byte Orientation;

			/// <summary>Whether the tile gets a collider from its tileset shape.</summary>
			public readonly bool Solid;

			public FreeTile(int x, int y, int tile, byte orientation = 0, bool solid = false)
			{
				X = x;
				Y = y;
				Tile = tile;
				Orientation = (byte)(orientation & (OrientRotationMask | OrientFlipX | OrientFlipY));
				Solid = solid;
			}

			public FreeTile WithPosition(int x, int y) => new(x, y, Tile, Orientation, Solid);
			public FreeTile WithOrientation(byte orientation) => new(X, Y, Tile, orientation, Solid);
			public FreeTile WithSolid(bool solid) => new(X, Y, Tile, Orientation, solid);

			public bool Equals(FreeTile other) =>
				X == other.X && Y == other.Y && Tile == other.Tile && Orientation == other.Orientation && Solid == other.Solid;

			public override bool Equals(object obj) => obj is FreeTile other && Equals(other);
			public override int GetHashCode() => HashCode.Combine(X, Y, Tile, Orientation, Solid);
			public static bool operator ==(FreeTile a, FreeTile b) => a.Equals(b);
			public static bool operator !=(FreeTile a, FreeTile b) => !a.Equals(b);
		}

		/// <summary>Free tile positions stay within this many pixels of the layer origin, where every tile corner is exact in float; entries beyond it are skipped on load.</summary>
		public const int MaxFreeTilePixel = 1 << 24;

		// Anchors are bucketed into squares of this many layer pixels, so culling and picking only visit nearby tiles.

		private const int FreeBucketShift = 8;
		private const int FreeBucketPixels = 1 << FreeBucketShift;

		private readonly List<FreeTile> _freeTiles = new();

		// Bucket key => ascending indices into _freeTiles. Rebuilt lazily after anything but an append.
		private readonly Dictionary<long, List<int>> _freeBuckets = new();
		private readonly List<List<int>> _bucketHits = new();
		private bool _freeBucketsDirty;
		private int[] _freeDrawBuffer = Array.Empty<int>();

		private bool _freeExtentsDirty;
		private int _freeMinX, _freeMinY, _freeMaxX, _freeMaxY;
		private int _solidFreeTileCount;

		private readonly List<FreeTile> _ghostTiles = new();
		private uint _ghostFrame;
		private Color _ghostTint;

		public int FreeTileCount => _freeTiles.Count;

		/// <summary>How many free tiles have collision on.</summary>
		public int SolidFreeTileCount => _solidFreeTileCount;

		/// <summary>Free tiles in draw order, bottom first.</summary>
		public IReadOnlyList<FreeTile> FreeTiles => _freeTiles;

		/// <summary>Changes whenever list indices shift (insert, remove, clear, load), so callers holding indices know to drop them.</summary>
		public int FreeTileRevision { get; private set; }

		public FreeTile GetFreeTile(int index) => _freeTiles[index];

		/// <summary>Appends a free tile on top of the others and returns its index.</summary>
		public int AddFreeTile(FreeTile tile)
		{
			_freeTiles.Add(tile);
			var index = _freeTiles.Count - 1;

			if (!_freeBucketsDirty)
				BucketFor(tile, create: true).Add(index);

			GrowFreeExtents(tile);
			OnFreeTileChanged(default, tile);
			return index;
		}

		public void InsertFreeTile(int index, FreeTile tile)
		{
			if (index == _freeTiles.Count)
			{
				AddFreeTile(tile);
				FreeTileRevision++;
				return;
			}

			_freeTiles.Insert(index, tile);
			_freeBucketsDirty = true;
			GrowFreeExtents(tile);
			FreeTileRevision++;
			OnFreeTileChanged(default, tile);
		}

		public void RemoveFreeTileAt(int index)
		{
			var removed = _freeTiles[index];
			_freeTiles.RemoveAt(index);

			var bucket = _freeBucketsDirty ? null : BucketFor(removed, create: false);
			if (index == _freeTiles.Count && bucket is { Count: > 0 } && bucket[^1] == index)
				bucket.RemoveAt(bucket.Count - 1);
			else
				_freeBucketsDirty = true;

			_freeExtentsDirty = true;
			FreeTileRevision++;
			OnFreeTileChanged(removed, default);
		}

		/// <summary>Replaces a free tile in place, keeping its draw order.</summary>
		public void SetFreeTile(int index, FreeTile tile)
		{
			var old = _freeTiles[index];
			if (old == tile)
				return;

			_freeTiles[index] = tile;
			if (old.X == tile.X && old.Y == tile.Y)
			{
				OnFreeTileChanged(old, tile);
				return;
			}

			if (!_freeBucketsDirty && BucketKey(old.X, old.Y) != BucketKey(tile.X, tile.Y))
				MoveBetweenBuckets(index, old, tile);

			// A tile leaving the edge of the extents may shrink them; anywhere else it can only grow them.
			if (old.X > _freeMinX && old.X < _freeMaxX && old.Y > _freeMinY && old.Y < _freeMaxY)
				GrowFreeExtents(tile);
			else
				_freeExtentsDirty = true;

			OnFreeTileChanged(old, tile);
		}

		public void ClearFreeTiles()
		{
			if (_freeTiles.Count == 0)
				return;

			var hadSolid = _solidFreeTileCount > 0;
			_freeTiles.Clear();
			_freeBuckets.Clear();
			_freeBucketsDirty = false;
			_freeExtentsDirty = false;
			_solidFreeTileCount = 0;
			FreeTileRevision++;
			_areBoundsDirty = true;

			if (hadSolid)
				_freeShapesDirty = true;
		}

		private void OnFreeTileChanged(FreeTile before, FreeTile after)
		{
			_areBoundsDirty = true;

			if (before.Solid) _solidFreeTileCount--;
			if (after.Solid) _solidFreeTileCount++;

			if (before.Solid || after.Solid)
				_freeShapesDirty = true;
		}

		/// <summary>The tile's footprint in layer-local pixels. A quarter turn of a non-square tile swaps its sides about the centre.</summary>
		public RectangleF GetFreeTileRect(FreeTile tile)
		{
			float w = TileWidth, h = TileHeight;
			if ((tile.Orientation & 1) == 0 || w == h)
				return new RectangleF(tile.X, tile.Y, w, h);

			return new RectangleF(tile.X + (w - h) * 0.5f, tile.Y + (h - w) * 0.5f, h, w);
		}

		/// <summary>Topmost free tile whose footprint contains a layer-local pixel point, or -1.</summary>
		public int FindFreeTileAt(Vector2 localPixel)
		{
			if (_freeTiles.Count == 0)
				return -1;

			EnsureFreeBuckets();
			var reach = Math.Max(TileWidth, TileHeight);
			var best = -1;
			foreach (var bucket in BucketsIn(localPixel.X - reach, localPixel.Y - reach, localPixel.X + reach, localPixel.Y + reach))
			{
				for (var i = bucket.Count - 1; i >= 0 && bucket[i] > best; i--)
				{
					if (GetFreeTileRect(_freeTiles[bucket[i]]).Contains(localPixel))
					{
						best = bucket[i];
						break;
					}
				}
			}

			return best;
		}

		/// <summary>Adds, in ascending order, the indices of free tiles whose footprint overlaps a layer-local rectangle.</summary>
		public void FindFreeTiles(RectangleF localRect, List<int> into)
		{
			if (_freeTiles.Count == 0)
				return;

			EnsureFreeBuckets();
			var reach = Math.Max(TileWidth, TileHeight);
			var start = into.Count;
			foreach (var bucket in BucketsIn(localRect.X - reach, localRect.Y - reach, localRect.Right + reach, localRect.Bottom + reach))
			{
				foreach (var index in bucket)
				{
					if (GetFreeTileRect(_freeTiles[index]).Intersects(localRect))
						into.Add(index);
				}
			}

			into.Sort(start, into.Count - start, null);
		}

		/// <summary>Topmost free tile with this exact position, tile and orientation, or -1.</summary>
		public int IndexOfFreeTile(int x, int y, int tile, byte orientation)
		{
			if (_freeTiles.Count == 0)
				return -1;

			EnsureFreeBuckets();
			if (!_freeBuckets.TryGetValue(BucketKey(x, y), out var bucket))
				return -1;

			for (var i = bucket.Count - 1; i >= 0; i--)
			{
				var t = _freeTiles[bucket[i]];
				if (t.X == x && t.Y == y && t.Tile == tile && t.Orientation == orientation)
					return bucket[i];
			}

			return -1;
		}

		/// <summary>Maps a world point into the layer's local tile-pixel space, the inverse of <see cref="LocalTileSpaceToWorld"/>.</summary>
		public Vector2 WorldToLocalTileSpace(Vector2 world) => WorldToLocal(world);

		/// <summary>Draws tinted preview tiles above the layer for this frame and the next only, so a preview nobody refreshes disappears.</summary>
		public void ShowFreeTileGhost(IReadOnlyList<FreeTile> tiles, Color tint)
		{
			_ghostTiles.Clear();
			for (var i = 0; i < tiles.Count; i++)
				_ghostTiles.Add(tiles[i]);

			_ghostTint = tint;
			_ghostFrame = Voltage.Utils.Time.FrameCount;
		}

		private bool HasLiveGhost => _ghostTiles.Count > 0 && Voltage.Utils.Time.FrameCount - _ghostFrame <= 1;

		/// <summary>A live placement preview can sit outside the painted bounds, so it keeps the layer drawn.</summary>
		public override bool IsVisibleFromCamera(Camera camera) => base.IsVisibleFromCamera(camera) || HasLiveGhost;

		#region Buckets

		// Every int anchor's bucket lies inside this range, and clamping to it keeps bucket loops from overflowing.
		private const int MaxBucket = int.MaxValue / FreeBucketPixels + 1;

		private static int BucketOf(float pixel)
		{
			var b = Math.Floor(pixel / FreeBucketPixels);
			return double.IsNaN(b) ? 0 : (int)Math.Clamp(b, -MaxBucket, MaxBucket);
		}

		private static int BucketOf(int pixel) => pixel >> FreeBucketShift;

		private static long BucketKey(int x, int y) => Key(BucketOf(x), BucketOf(y));

		private List<int> BucketFor(FreeTile tile, bool create)
		{
			var key = BucketKey(tile.X, tile.Y);
			if (_freeBuckets.TryGetValue(key, out var bucket) || !create)
				return bucket;

			bucket = new List<int>();
			_freeBuckets[key] = bucket;
			return bucket;
		}

		private void EnsureFreeBuckets()
		{
			if (!_freeBucketsDirty)
				return;

			_freeBucketsDirty = false;
			foreach (var bucket in _freeBuckets.Values)
				bucket.Clear();

			for (var i = 0; i < _freeTiles.Count; i++)
				BucketFor(_freeTiles[i], create: true).Add(i);
		}

		// Keeps both buckets ascending, so a moved tile costs a search instead of a rebuild.
		private void MoveBetweenBuckets(int index, FreeTile from, FreeTile to)
		{
			var source = BucketFor(from, create: false);
			var at = source?.BinarySearch(index) ?? -1;
			if (at < 0)
			{
				_freeBucketsDirty = true;
				return;
			}

			source.RemoveAt(at);
			var target = BucketFor(to, create: true);
			var insert = target.BinarySearch(index);
			target.Insert(insert < 0 ? ~insert : insert, index);
		}

		// The non-empty buckets covering a layer-local anchor range: by key range when small, else by scanning the occupied buckets.
		// Reuses one list, so callers must finish with it before the next call.
		private List<List<int>> BucketsIn(float minX, float minY, float maxX, float maxY)
		{
			_bucketHits.Clear();
			int bx0 = BucketOf(minX), bx1 = BucketOf(maxX), by0 = BucketOf(minY), by1 = BucketOf(maxY);
			var span = ((long)bx1 - bx0 + 1) * ((long)by1 - by0 + 1);

			if (span <= _freeBuckets.Count)
			{
				for (var by = by0; by <= by1; by++)
				for (var bx = bx0; bx <= bx1; bx++)
				{
					if (_freeBuckets.TryGetValue(Key(bx, by), out var bucket) && bucket.Count > 0)
						_bucketHits.Add(bucket);
				}

				return _bucketHits;
			}

			foreach (var (key, bucket) in _freeBuckets)
			{
				var bx = (int)(key >> 32);
				var by = (int)(uint)key;
				if (bucket.Count > 0 && bx >= bx0 && bx <= bx1 && by >= by0 && by <= by1)
					_bucketHits.Add(bucket);
			}

			return _bucketHits;
		}

		#endregion

		#region Extents

		private void GrowFreeExtents(FreeTile tile)
		{
			if (_freeExtentsDirty)
				return;

			if (_freeTiles.Count == 1)
			{
				_freeMinX = _freeMaxX = tile.X;
				_freeMinY = _freeMaxY = tile.Y;
				return;
			}

			if (tile.X < _freeMinX) _freeMinX = tile.X;
			if (tile.X > _freeMaxX) _freeMaxX = tile.X;
			if (tile.Y < _freeMinY) _freeMinY = tile.Y;
			if (tile.Y > _freeMaxY) _freeMaxY = tile.Y;
		}

		/// <summary>Layer-local pixel box around every free tile, or false when there are none.</summary>
		private bool TryGetFreeExtents(out RectangleF box)
		{
			box = RectangleF.Empty;
			if (_freeTiles.Count == 0)
				return false;

			if (_freeExtentsDirty)
			{
				_freeExtentsDirty = false;
				_freeMinX = _freeMinY = int.MaxValue;
				_freeMaxX = _freeMaxY = int.MinValue;

				foreach (var tile in _freeTiles)
				{
					if (tile.X < _freeMinX) _freeMinX = tile.X;
					if (tile.X > _freeMaxX) _freeMaxX = tile.X;
					if (tile.Y < _freeMinY) _freeMinY = tile.Y;
					if (tile.Y > _freeMaxY) _freeMaxY = tile.Y;
				}
			}

			float tw = TileWidth, th = TileHeight;
			var pad = Math.Abs(tw - th) * 0.5f;
			box = new RectangleF(_freeMinX - pad, _freeMinY - pad,
				(float)_freeMaxX - _freeMinX + tw + pad * 2, (float)_freeMaxY - _freeMinY + th + pad * 2);
			return true;
		}

		#endregion

		#region Rendering

		private void DrawFreeTiles(Batcher batcher, in TileTransform xform, RectangleF cameraBounds, int tw, int th,
			TilesetRuntime tileset, bool animated, float animTime, Texture2D texture, Rectangle[] rects, int rectCount,
			Color color, float rotation, Vector2 scale, float layerDepth)
		{
			var count = CollectVisibleFreeTiles(xform, cameraBounds, rotation, tw, th);

			for (var i = 0; i < count; i++)
			{
				var tile = _freeTiles[_freeDrawBuffer[i]];
				var frame = animated ? tileset.ResolveFrame(tile.Tile, animTime) : tile.Tile;
				if ((uint)frame >= (uint)rectCount)
					continue;

				DrawTile(batcher, texture, rects[frame], xform.ToWorld(tile.X, tile.Y), xform, tile.X, tile.Y, tw, th,
					color, rotation, scale, tile.Orientation, layerDepth);
			}
		}

		private void DrawGhostTiles(Batcher batcher, in TileTransform xform, int tw, int th, TilesetRuntime tileset,
			bool animated, float animTime, Texture2D texture, Rectangle[] rects, float rotation, Vector2 scale,
			float layerDepth)
		{
			foreach (var tile in _ghostTiles)
			{
				var frame = animated ? tileset.ResolveFrame(tile.Tile, animTime) : tile.Tile;
				if ((uint)frame >= (uint)rects.Length)
					continue;

				DrawTile(batcher, texture, rects[frame], xform.ToWorld(tile.X, tile.Y), xform, tile.X, tile.Y, tw, th,
					_ghostTint, rotation, scale, tile.Orientation, layerDepth);
			}
		}

		// Fills _freeDrawBuffer with the indices of free tiles that may be on screen, in draw order. No allocation once the buffer has grown.
		private int CollectVisibleFreeTiles(in TileTransform xform, RectangleF cameraBounds, float rotation, int tw, int th)
		{
			EnsureFreeBuckets();
			var margin = Math.Max(tw, th);
			var count = 0;
			var last = -1;
			var sorted = true;

			if (rotation == 0f)
			{
				var a = WorldToLocal(new Vector2(cameraBounds.X, cameraBounds.Y));
				var b = WorldToLocal(new Vector2(cameraBounds.Right, cameraBounds.Bottom));
				var minX = Math.Min(a.X, b.X) - margin;
				var maxX = Math.Max(a.X, b.X) + margin;
				var minY = Math.Min(a.Y, b.Y) - margin;
				var maxY = Math.Max(a.Y, b.Y) + margin;

				var span = ((long)BucketOf(maxX) - BucketOf(minX) + 1) * ((long)BucketOf(maxY) - BucketOf(minY) + 1);
				if (span <= _freeBuckets.Count)
				{
					foreach (var bucket in BucketsIn(minX, minY, maxX, maxY))
						CollectBucket(bucket, minX, minY, maxX, maxY, ref count, ref last, ref sorted);
				}
				else
				{
					// Zoomed out over most buckets: a walk in list order costs the same and is already in draw order.
					for (var index = 0; index < _freeTiles.Count; index++)
						CollectTile(index, minX, minY, maxX, maxY, ref count, ref last, ref sorted);
				}
			}
			else
			{
				foreach (var (key, bucket) in _freeBuckets)
				{
					if (bucket.Count == 0)
						continue;

					var x0 = (float)(int)(key >> 32) * FreeBucketPixels - margin;
					var y0 = (float)(int)(uint)key * FreeBucketPixels - margin;
					if (!LocalBoxIntersectsCamera(xform, x0, y0, FreeBucketPixels + margin * 2f, FreeBucketPixels + margin * 2f, cameraBounds))
						continue;

					CollectBucket(bucket, float.MinValue, float.MinValue, float.MaxValue, float.MaxValue,
						ref count, ref last, ref sorted);
				}
			}

			if (!sorted)
				Array.Sort(_freeDrawBuffer, 0, count);

			return count;
		}

		private void CollectBucket(List<int> bucket, float minX, float minY, float maxX, float maxY,
			ref int count, ref int last, ref bool sorted)
		{
			for (var i = 0; i < bucket.Count; i++)
				CollectTile(bucket[i], minX, minY, maxX, maxY, ref count, ref last, ref sorted);
		}

		private void CollectTile(int index, float minX, float minY, float maxX, float maxY,
			ref int count, ref int last, ref bool sorted)
		{
			var tile = _freeTiles[index];
			if (tile.X < minX || tile.X > maxX || tile.Y < minY || tile.Y > maxY)
				return;

			if (count == _freeDrawBuffer.Length)
				Array.Resize(ref _freeDrawBuffer, Math.Max(64, count * 2));

			_freeDrawBuffer[count++] = index;
			if (index < last)
				sorted = false;

			last = index;
		}

		#endregion

		#region Serialization

		// One entry per tile, "x,y,tile,orientation,solid", invariant culture so files read the same on every machine.
		private void SaveFreeTilesTo(TilemapRendererComponentData data)
		{
			if (_freeTiles.Count == 0)
			{
				data.FreeTiles = Array.Empty<string>();
				return;
			}

			var entries = new string[_freeTiles.Count];
			for (var i = 0; i < entries.Length; i++)
			{
				var t = _freeTiles[i];
				entries[i] = string.Create(CultureInfo.InvariantCulture,
					$"{t.X},{t.Y},{t.Tile},{t.Orientation},{(t.Solid ? 1 : 0)}");
			}

			data.FreeTiles = entries;
		}

		private void LoadFreeTilesFrom(TilemapRendererComponentData data)
		{
			_freeTiles.Clear();
			_freeBuckets.Clear();
			_freeBucketsDirty = true;
			_freeExtentsDirty = true;
			_solidFreeTileCount = 0;
			_freeShapesDirty = true;
			FreeTileRevision++;

			var entries = data.FreeTiles;
			if (entries == null)
				return;

			var skipped = 0;
			foreach (var entry in entries)
			{
				if (!TryParseFreeTile(entry, out var tile))
				{
					skipped++;
					continue;
				}

				_freeTiles.Add(tile);
				if (tile.Solid) _solidFreeTileCount++;
			}

			if (skipped > 0)
				Debug.Warn($"[TilemapRenderer] Skipped {skipped} malformed free tile entr{(skipped == 1 ? "y" : "ies")} while loading.");
		}

		/// <summary>Parses "x,y,tile[,orientation[,solid]]". Anything else, or a negative tile index, is rejected.</summary>
		internal static bool TryParseFreeTile(string entry, out FreeTile tile)
		{
			tile = default;
			if (string.IsNullOrEmpty(entry))
				return false;

			Span<int> values = stackalloc int[5];
			values.Clear();
			var span = entry.AsSpan();
			var field = 0;

			while (field < values.Length)
			{
				var comma = span.IndexOf(',');
				var part = comma < 0 ? span : span[..comma];
				if (!int.TryParse(part, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out values[field]))
					return false;

				field++;
				if (comma < 0)
					break;

				span = span[(comma + 1)..];
				if (field == values.Length)
					return false;
			}

			if (field < 3 || values[2] < 0 || values[3] < 0 || values[3] > byte.MaxValue ||
			    Math.Abs((long)values[0]) > MaxFreeTilePixel || Math.Abs((long)values[1]) > MaxFreeTilePixel)
				return false;

			tile = new FreeTile(values[0], values[1], values[2], (byte)values[3], values[4] != 0);
			return true;
		}

		#endregion
	}
}
