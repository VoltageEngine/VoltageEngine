using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Voltage.Tilesets;

namespace Voltage
{
	public partial class TilemapRenderer
	{
		/// <summary>One collider shape of the solid free tiles, in layer-local pixels: a polygon when <see cref="Points"/> is set, a circle when <see cref="Radius"/> is above zero, else <see cref="Box"/>.</summary>
		public readonly struct FreeTileShape
		{
			/// <summary>The box itself, or the circle's bounding square.</summary>
			public readonly RectangleF Box;
			public readonly float Radius;

			/// <summary>Clockwise polygon points, or null.</summary>
			public readonly Vector2[] Points;
			public readonly Vector2 OneWayNormal;

			public FreeTileShape(RectangleF box, float radius, Vector2[] points, Vector2 oneWayNormal)
			{
				Box = box;
				Radius = radius;
				Points = points;
				OneWayNormal = oneWayNormal;
			}
		}

		private List<FreeTileShape> _freeShapes;
		private bool _freeShapesDirty = true;

		/// <summary>Collider shapes of the solid free tiles, boxes that line up edge to edge merged. Cached until a solid free tile or the tileset changes.</summary>
		public IReadOnlyList<FreeTileShape> GetFreeTileShapes()
		{
			if (_freeShapesDirty || _freeShapes == null)
			{
				_freeShapes = BuildFreeTileShapes();
				_freeShapesDirty = false;
			}

			return _freeShapes;
		}

		private List<FreeTileShape> BuildFreeTileShapes()
		{
			var shapes = new List<FreeTileShape>();
			if (_solidFreeTileCount == 0)
				return shapes;

			var tileset = ResolvedTileset?.Asset;
			float tw = TileWidth, th = TileHeight;
			var boxes = new List<RectangleF>();

			foreach (var tile in _freeTiles)
			{
				if (!tile.Solid)
					continue;

				// Same rule as cells: no tileset or no tile entry means a plain box.
				var info = tileset?.GetTileInfo(tile.Tile);
				var shape = info?.CollisionShape ?? TileCollisionShape.Box;
				var normal = info?.OneWay == true ? OrientVector(new Vector2(0f, -1f), tile.Orientation) : Vector2.Zero;

				switch (shape)
				{
					case TileCollisionShape.None:
						break;

					case TileCollisionShape.Box:
						if (normal == Vector2.Zero)
							boxes.Add(GetFreeTileRect(tile));
						else
							shapes.Add(new FreeTileShape(GetFreeTileRect(tile), 0f, null, normal));
						break;

					case TileCollisionShape.Circle:
						shapes.Add(new FreeTileShape(GetFreeTileRect(tile), Math.Min(tw, th) / 2f, null, normal));
						break;

					case TileCollisionShape.Custom:
						var customPoints = CustomPoints(tileset, tile.Tile, Vector2.Zero, tw, th);
						if (customPoints != null)
							AddFreePolygon(shapes, customPoints, tile, tw, th, normal);
						break;

					default:
						AddFreePolygon(shapes, SlopePoints(shape, Vector2.Zero, (int)tw, (int)th), tile, tw, th, normal);
						break;
				}
			}

			MergeFreeBoxes(boxes);
			foreach (var box in boxes)
				shapes.Add(new FreeTileShape(box, 0f, null, Vector2.Zero));

			return shapes;
		}

		// Orients tile-local points about the tile centre, moves them to the tile, and keeps them clockwise.
		private static void AddFreePolygon(List<FreeTileShape> shapes, Vector2[] points, FreeTile tile, float tw,
			float th, Vector2 normal)
		{
			var centre = new Vector2(tw * 0.5f, th * 0.5f);
			var min = new Vector2(float.MaxValue);
			var max = new Vector2(float.MinValue);

			for (var i = 0; i < points.Length; i++)
			{
				var p = centre + OrientVector(points[i] - centre, tile.Orientation) + new Vector2(tile.X, tile.Y);
				points[i] = p;
				min = Vector2.Min(min, p);
				max = Vector2.Max(max, p);
			}

			// A single mirror turns the winding counter-clockwise; Polygon expects clockwise.
			var flips = ((tile.Orientation & OrientFlipX) != 0 ? 1 : 0) + ((tile.Orientation & OrientFlipY) != 0 ? 1 : 0);
			if (flips == 1)
				Array.Reverse(points);

			var area = PolygonArea(points);
			if (!float.IsFinite(area) || Math.Abs(area) < 0.5f)
				return;

			shapes.Add(new FreeTileShape(new RectangleF(min.X, min.Y, max.X - min.X, max.Y - min.Y), 0f, points, normal));
		}

		/// <summary>Mirror, then quarter turns: the order the renderer applies a tile's orientation in.</summary>
		private static Vector2 OrientVector(Vector2 v, byte orientation)
		{
			if ((orientation & OrientFlipX) != 0) v.X = -v.X;
			if ((orientation & OrientFlipY) != 0) v.Y = -v.Y;

			for (var turn = orientation & OrientRotationMask; turn > 0; turn--)
				v = new Vector2(-v.Y, v.X);

			return v;
		}

		/// <summary>Joins boxes that share a row and touch or overlap, then joins the resulting strips that share a column.</summary>
		internal static void MergeFreeBoxes(List<RectangleF> boxes)
		{
			if (boxes.Count < 2)
				return;

			boxes.Sort(static (a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y)
				: a.Height != b.Height ? a.Height.CompareTo(b.Height) : a.X.CompareTo(b.X));
			MergeRuns(boxes, horizontal: true);

			boxes.Sort(static (a, b) => a.X != b.X ? a.X.CompareTo(b.X)
				: a.Width != b.Width ? a.Width.CompareTo(b.Width) : a.Y.CompareTo(b.Y));
			MergeRuns(boxes, horizontal: false);
		}

		private static void MergeRuns(List<RectangleF> boxes, bool horizontal)
		{
			var write = 0;

			for (var i = 0; i < boxes.Count; i++)
			{
				var box = boxes[i];

				if (write > 0)
				{
					var prev = boxes[write - 1];
					var joins = horizontal
						? prev.Y == box.Y && prev.Height == box.Height && box.X <= prev.Right
						: prev.X == box.X && prev.Width == box.Width && box.Y <= prev.Bottom;

					if (joins)
					{
						boxes[write - 1] = horizontal
							? new RectangleF(prev.X, prev.Y, Math.Max(prev.Right, box.Right) - prev.X, prev.Height)
							: new RectangleF(prev.X, prev.Y, prev.Width, Math.Max(prev.Bottom, box.Bottom) - prev.Y);
						continue;
					}
				}

				boxes[write++] = box;
			}

			boxes.RemoveRange(write, boxes.Count - write);
		}

		private void AddFreeTileColliders(List<Collider> result)
		{
			if (_solidFreeTileCount == 0)
				return;

			var offset = _localOffset;

			foreach (var shape in GetFreeTileShapes())
			{
				Collider collider;

				if (shape.Points != null)
				{
					// PolygonCollider recentres the array it is given, so never hand it the cached one.
					var points = new Vector2[shape.Points.Length];
					for (var i = 0; i < points.Length; i++)
						points[i] = shape.Points[i] + offset;

					collider = new PolygonCollider(points);
				}
				else if (shape.Radius > 0f)
				{
					collider = new CircleCollider(shape.Radius);
					collider.SetLocalOffset(shape.Box.Center + offset);
				}
				else
				{
					collider = new BoxCollider(shape.Box.X + offset.X, shape.Box.Y + offset.Y, shape.Box.Width,
						shape.Box.Height);
				}

				ConfigureCollider(collider, shape.OneWayNormal);
				result.Add(collider);
			}
		}
	}
}
