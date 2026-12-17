using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Voltage.Editor.Undo.ComponentActions;
using Voltage.Editor.Undo.Core;
using FreeTile = Voltage.TilemapRenderer.FreeTile;
using Op = Voltage.Editor.Undo.ComponentActions.FreeTileUndoAction.Op;

namespace Voltage.Editor.Tools.Tilemap
{
	/// <summary>
	/// Tiles lifted from a layer. With grid cells, cells are relative to an origin cell and free tiles to that cell's
	/// corner in pixels. With free tiles alone, they are relative to their own top-left.
	/// </summary>
	public sealed class TileClipboard
	{
		public readonly List<TileRegionUndoAction.CellState> Cells = new();
		public readonly List<FreeTile> Free = new();
		public int TileWidth;
		public int TileHeight;
		public string TilesetKey;

		/// <summary>Pixel size of everything held, measured from the origin.</summary>
		public Point PixelSize;

		public bool HasCells => Cells.Count > 0;
		public int Count => Cells.Count + Free.Count;
	}

	public partial class TilePaintTool
	{
		// Editor-internal, like the entity clipboard: it survives layer and scene changes but never reaches the OS clipboard.
		private TileClipboard _clipboard;

		// Tiles following the cursor until a click places them: the clipboard for a paste, a fresh lift for a duplicate.
		private TileClipboard _floating;
		private string _floatingVerb;
		private Point _ghostAnchor;
		private TileClipboard _ghostSource;
		private readonly List<FreeTile> _pasteGhost = new();

		public bool CanPaste => _clipboard != null;

		/// <summary>A paste or duplicate is following the cursor, waiting for the click that places it.</summary>
		public bool IsPlacing => _floating != null;

		private static string TilesetKey(TilemapRenderer map)
		{
			var reference = map.Tileset;
			return reference.AssetGuid != Guid.Empty ? reference.AssetGuid.ToString() : reference.AssetPath ?? string.Empty;
		}

		/// <summary>Copies the selection: stacks, orientation, collision and free tiles with their pixel offsets.</summary>
		private TileClipboard Lift()
		{
			if (Target?.Entity == null || !HasAnySelection)
				return null;

			int tw = Target.TileWidth, th = Target.TileHeight;
			var clip = new TileClipboard { TileWidth = tw, TileHeight = th, TilesetKey = TilesetKey(Target) };

			long minX = long.MaxValue, minY = long.MaxValue, maxX = long.MinValue, maxY = long.MinValue;

			foreach (var cell in _selectedCells)
			{
				minX = Math.Min(minX, (long)cell.X * tw);
				minY = Math.Min(minY, (long)cell.Y * th);
				maxX = Math.Max(maxX, ((long)cell.X + 1) * tw);
				maxY = Math.Max(maxY, ((long)cell.Y + 1) * th);
			}

			foreach (var index in _freeSelected)
			{
				var rect = Target.GetFreeTileRect(Target.GetFreeTile(index));
				minX = Math.Min(minX, (long)Math.Floor(rect.Left));
				minY = Math.Min(minY, (long)Math.Floor(rect.Top));
				maxX = Math.Max(maxX, (long)Math.Ceiling(rect.Right));
				maxY = Math.Max(maxY, (long)Math.Ceiling(rect.Bottom));
			}

			// With cells the origin sits on a cell corner, so a paste lands the grid part back on the grid.
			if (_selectedCells.Count > 0)
			{
				minX = (long)Math.Floor(minX / (double)tw) * tw;
				minY = (long)Math.Floor(minY / (double)th) * th;
			}

			clip.PixelSize = new Point((int)(maxX - minX), (int)(maxY - minY));

			var originCell = new Point((int)(minX / tw), (int)(minY / th));
			foreach (var cell in _selectedCells)
			{
				clip.Cells.Add(new TileRegionUndoAction.CellState(cell.X - originCell.X, cell.Y - originCell.Y,
					Target.GetCellStack(cell.X, cell.Y), Target.GetOrientation(cell.X, cell.Y),
					Target.GetCollision(cell.X, cell.Y)));
			}

			foreach (var index in _freeSelected)
			{
				var tile = Target.GetFreeTile(index);
				clip.Free.Add(tile.WithPosition((int)(tile.X - minX), (int)(tile.Y - minY)));
			}

			return clip;
		}

		public bool CopySelection()
		{
			var clip = Lift();
			if (clip == null)
				return false;

			_clipboard = clip;
			SelectionMessage = $"Copied {clip.Count} tiles.";
			return true;
		}

		/// <summary>Copies the selection, then deletes it as one undo step.</summary>
		public bool CutSelection()
		{
			var clip = Lift();
			if (clip == null)
				return false;

			_clipboard = clip;
			DeleteSelection("Cut");
			SelectionMessage = $"Cut {clip.Count} tiles.";
			return true;
		}

		/// <summary>Starts placing the clipboard: it follows the cursor in the game view until a click drops it. Escape cancels.</summary>
		public bool BeginPaste() => BeginPlacing(_clipboard, "Paste");

		/// <summary>Starts placing a copy of the selection, leaving the clipboard alone.</summary>
		public bool DuplicateSelection() => BeginPlacing(Lift(), "Duplicate");

		private bool BeginPlacing(TileClipboard clip, string verb)
		{
			if (clip == null || !CanPlace(clip))
				return false;

			CommitPendingStroke();
			Tool = TileTool.Select;
			_floating = clip;
			_floatingVerb = verb;
			_ghostSource = null;
			SelectionMessage = "Click in the game view to place the tiles. Escape cancels.";
			return true;
		}

		// Tile indices only mean the same artwork on the same tileset, and offsets only line up at the same tile size.
		private bool CanPlace(TileClipboard clip)
		{
			if (Target?.Entity == null)
			{
				SelectionMessage = "Paste blocked: choose a tilemap layer to paste into.";
				return false;
			}

			if (clip.TileWidth != Target.TileWidth || clip.TileHeight != Target.TileHeight)
			{
				SelectionMessage = $"Paste blocked: the copied tiles are {clip.TileWidth}x{clip.TileHeight} and this " +
					$"layer's are {Target.TileWidth}x{Target.TileHeight}.";
				return false;
			}

			if (!string.Equals(clip.TilesetKey, TilesetKey(Target), StringComparison.OrdinalIgnoreCase))
			{
				SelectionMessage = "Paste blocked: the copied tiles use a different tileset from this layer.";
				return false;
			}

			return true;
		}

		/// <summary>Pastes the clipboard. <paramref name="anchor"/> is its top-left: a cell when it holds grid cells, otherwise a layer pixel.</summary>
		public bool PasteAt(Point anchor) => Place(_clipboard, anchor, "Paste");

		/// <summary>Drops the tiles being placed at <paramref name="anchor"/> (see <see cref="PasteAt"/>) and ends placing.</summary>
		public bool PlaceFloatingAt(Point anchor)
		{
			var clip = _floating;
			var placed = Place(clip, anchor, _floatingVerb);
			_floating = null;
			return placed;
		}

		/// <summary>
		/// Writes the tiles as one undo step and selects them. Cells replace what is at the destination; cells the
		/// clipboard does not hold are left alone. Free tiles go on top of the layer's free tiles.
		/// </summary>
		private bool Place(TileClipboard clip, Point anchor, string verb)
		{
			if (clip == null || !CanPlace(clip))
				return false;

			ClearTileSelection();

			var description = $"{verb} {clip.Count} tiles";
			var pixel = clip.HasCells ? new Point(anchor.X * clip.TileWidth, anchor.Y * clip.TileHeight) : anchor;

			EditorChangeTracker.IEditorAction region = null;
			if (clip.HasCells)
			{
				var before = new List<TileRegionUndoAction.CellState>(clip.Cells.Count);
				var after = new List<TileRegionUndoAction.CellState>(clip.Cells.Count);
				int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;

				foreach (var cell in clip.Cells)
					before.Add(Snapshot(anchor.X + cell.X, anchor.Y + cell.Y));

				foreach (var cell in clip.Cells)
				{
					int x = anchor.X + cell.X, y = anchor.Y + cell.Y;
					WriteCell(x, y, cell.Stack, cell.Orientation, cell.Solid);
					after.Add(Snapshot(x, y));
					_selectedCells.Add(new Point(x, y));

					minX = Math.Min(minX, x);
					minY = Math.Min(minY, y);
					maxX = Math.Max(maxX, x);
					maxY = Math.Max(maxY, y);
				}

				_selectBoxes.Add(new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1));
				if (Target.AutoBuildColliders) Target.RebuildColliders();

				region = new TileRegionUndoAction(Target, before, after, description,
					RestoreCells(null, null, new List<Point>(_selectedCells), new List<Rectangle>(_selectBoxes)));
			}

			EditorChangeTracker.IEditorAction free = null;
			if (clip.Free.Count > 0)
			{
				foreach (var tile in clip.Free)
				{
					var placed = tile.WithPosition(ClampPixel((long)pixel.X + tile.X), ClampPixel((long)pixel.Y + tile.Y));
					var index = Target.AddFreeTile(placed);
					_freeOps.Add(Op.Insert(index, placed));
					_freeSelected.Add(index);
				}

				_freeSelectedRevision = Target.FreeTileRevision;
				free = MakeFreeUndo(description, RestoreFree(null, new List<int>(_freeSelected)));
			}

			PushSelectionUndo(region, free, description);
			return true;
		}

		private Point FloatingAnchor(Vector2 local, Point cell)
		{
			if (!_floating.HasCells)
			{
				return new Point(
					SnapPixel(local.X - _floating.PixelSize.X * 0.5f), SnapPixel(local.Y - _floating.PixelSize.Y * 0.5f));
			}

			// Centred on the cursor, in whole cells.
			return new Point(
				cell.X - _floating.PixelSize.X / Math.Max(1, _floating.TileWidth) / 2,
				cell.Y - _floating.PixelSize.Y / Math.Max(1, _floating.TileHeight) / 2);
		}

		private void UpdateFloating(Vector2 local, Point cell)
		{
			// The click re-checks the layer; a layer change has already cancelled placing by then.
			if (Target?.Entity == null)
				return;

			var anchor = FloatingAnchor(local, cell);
			var pixel = _floating.HasCells
				? new Point(anchor.X * _floating.TileWidth, anchor.Y * _floating.TileHeight)
				: anchor;

			// Rebuilt only when the anchor moves; the bounds outline stands in for whatever is past the cap.
			if (!ReferenceEquals(_ghostSource, _floating) || anchor != _ghostAnchor)
			{
				_ghostSource = _floating;
				_ghostAnchor = anchor;
				_pasteGhost.Clear();

				foreach (var state in _floating.Cells)
				{
					foreach (var tile in state.Stack)
					{
						if (_pasteGhost.Count >= MaxGhostTiles)
							break;

						_pasteGhost.Add(new FreeTile(pixel.X + state.X * _floating.TileWidth,
							pixel.Y + state.Y * _floating.TileHeight, tile, state.Orientation));
					}
				}

				foreach (var tile in _floating.Free)
				{
					if (_pasteGhost.Count >= MaxGhostTiles)
						break;

					_pasteGhost.Add(tile.WithPosition(pixel.X + tile.X, pixel.Y + tile.Y));
				}
			}

			Target.ShowFreeTileGhost(_pasteGhost, Color.White * 0.6f);
			DrawLocalRect(new RectangleF(pixel.X, pixel.Y, _floating.PixelSize.X, _floating.PixelSize.Y), MoveColor);

			if (Input.LeftMouseButtonPressed)
				PlaceFloatingAt(anchor);
		}
	}
}
