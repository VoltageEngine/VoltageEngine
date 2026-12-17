using System;
using System.Collections.Generic;
using ImGuiNET;
using Microsoft.Xna.Framework;
using Voltage.Editor.Hotkeys;
using Voltage.Editor.Undo.ComponentActions;
using Voltage.Editor.Undo.Core;
using FreeTile = Voltage.TilemapRenderer.FreeTile;
using Op = Voltage.Editor.Undo.ComponentActions.FreeTileUndoAction.Op;

namespace Voltage.Editor.Tools.Tilemap
{
	public partial class TilePaintTool
	{
		/// <summary>Share of a cell or free tile a marquee must cover to select it. The editor's entity box select uses the same share.</summary>
		public const float MarqueeCoverage = 0.4f;

		// ponytail: past these counts only the bounds are outlined or previewed. Cull to the camera view if that reads too coarse.
		private const int MaxOutlinedItems = 512;
		private const int MaxGhostTiles = 4096;

		// A marquee over more cells than this walks the layer's tiles instead of the cell range.
		private const long MaxScannedCells = 65536;

		/// <summary>Cell-space bounds of each pick. Rotation turns the selection about their union.</summary>
		private readonly List<Rectangle> _selectBoxes = new();
		private readonly HashSet<Point> _selectedCells = new();
		public string SelectionMessage { get; private set; }

		private bool _isMarqueeing;
		private Vector2 _marqueeAnchor;
		private bool _marqueeAdditive;

		private bool _isMovingSelection;
		private Point _moveGrabCell;
		private Vector2 _moveGrabLocal;

		public bool HasTileSelection => _selectedCells.Count > 0;

		public int SelectedCellCount => _selectedCells.Count;

		/// <summary>Grid cells or free tiles are selected.</summary>
		public bool HasAnySelection => HasTileSelection || HasFreeSelection;

		public void ClearTileSelection()
		{
			_selectBoxes.Clear();
			_selectedCells.Clear();
			ClearFreeSelection();
			SelectionMessage = null;
			_floating = null;
			CancelSelectionGesture();
		}

		public void CancelSelectionGesture()
		{
			_isMarqueeing = false;
			_isMovingSelection = false;
		}

		private static long CellKey(int x, int y) => (long)x << 32 ^ (uint)y;

		private bool IsCellSelected(Point cell) => _selectedCells.Contains(cell);

		private bool IsOccupied(int x, int y) => Target.HasTile(x, y) || Target.GetCollision(x, y);

		/// <summary>True when the cursor is over something selected, so a click there drags the selection instead of picking a layer.</summary>
		private bool IsOverSelection(Vector2 worldMouse) =>
			IsCellSelected(WorldToCell(worldMouse)) || IsOverFreeSelection(worldMouse);

		#region Marquee and drag

		/// <summary>Marquee-select placed tiles, grid cells and free tiles alike, then drag the selection to move it.</summary>
		private void UpdateSelect(Vector2 worldMouse, Point cell)
		{
			var local = ToLocal(worldMouse);
			ValidateFreeSelection();

			if (_floating != null)
			{
				UpdateFloating(local, cell);
				return;
			}

			if (_isMovingSelection)
			{
				UpdateSelectionDrag(local, cell);
				return;
			}

			DrawSelectionOutlines(Point.Zero, SelectColor);

			if (_isMarqueeing)
			{
				var box = LocalBox(_marqueeAnchor, local);
				DrawLocalRect(box, SelectColor);

				if (!Input.LeftMouseButtonReleased)
					return;

				_isMarqueeing = false;
				SelectLocalRegion(box, _marqueeAdditive);
				return;
			}

			var hit = Target?.Entity != null ? Target.FindFreeTileAt(local) : -1;
			if (hit >= 0)
				DrawLocalRect(Target.GetFreeTileRect(Target.GetFreeTile(hit)), HighlightColor);
			else
				DrawCellOutline(cell.X, cell.Y, 1, 1, HighlightColor);

			if (!Input.LeftMouseButtonPressed)
				return;

			var io = ImGui.GetIO();
			var additive = io.KeyCtrl || io.KeySuper || io.KeyShift;

			if (!additive && Target?.Entity != null && (hit >= 0 || IsOccupied(cell.X, cell.Y)))
			{
				// Pressing something not yet selected picks just that and drags it straight away.
				if (!IsCellSelected(cell) && !(hit >= 0 && IsFreeSelected(hit)))
				{
					ClearTileSelection();
					SelectAt(local);
				}

				_isMovingSelection = true;
				_moveGrabCell = cell;
				_moveGrabLocal = local;
				return;
			}

			_isMarqueeing = true;
			_marqueeAdditive = additive;
			_marqueeAnchor = local;
		}

		/// <summary>
		/// Selects every occupied cell and free tile that a layer-local pixel box covers by at least
		/// <see cref="MarqueeCoverage"/>. A box under a pixel across is a click: the topmost thing at that point.
		/// </summary>
		public void SelectLocalRegion(RectangleF box, bool additive = false)
		{
			if (!additive)
				ClearTileSelection();

			if (Target?.Entity == null)
				return;

			if (box.Width < 1f && box.Height < 1f)
			{
				SelectAt(box.Location);
				return;
			}

			float tw = Target.TileWidth, th = Target.TileHeight;
			var x0 = (int)Math.Floor(box.Left / tw);
			var y0 = (int)Math.Floor(box.Top / th);
			var x1 = (int)Math.Floor(box.Right / tw);
			var y1 = (int)Math.Floor(box.Bottom / th);

			int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;

			void Take(int x, int y)
			{
				if (x < x0 || x > x1 || y < y0 || y > y1)
					return;

				if (Coverage(new RectangleF(x * tw, y * th, tw, th), box) < MarqueeCoverage)
					return;

				_selectedCells.Add(new Point(x, y));
				minX = Math.Min(minX, x);
				minY = Math.Min(minY, y);
				maxX = Math.Max(maxX, x);
				maxY = Math.Max(maxY, y);
			}

			if ((long)(x1 - x0 + 1) * (y1 - y0 + 1) <= MaxScannedCells)
			{
				for (var y = y0; y <= y1; y++)
				for (var x = x0; x <= x1; x++)
				{
					if (IsOccupied(x, y))
						Take(x, y);
				}
			}
			else
			{
				foreach (var (x, y, _) in Target.EnumerateTiles())
					Take(x, y);

				foreach (var (x, y) in Target.EnumerateCollision())
					Take(x, y);
			}

			if (minX <= maxX)
				_selectBoxes.Add(new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1));

			SelectFreeRegion(box, true, MarqueeCoverage);
		}

		/// <summary>Adds the topmost thing at a layer-local point: a free tile first, else the occupied cell under it.</summary>
		private void SelectAt(Vector2 local)
		{
			var hit = Target.FindFreeTileAt(local);
			if (hit >= 0)
			{
				SelectFreeRegion(new RectangleF(local.X, local.Y, 0f, 0f), true);
				return;
			}

			var cell = new Point(
				(int)Math.Floor(local.X / Target.TileWidth), (int)Math.Floor(local.Y / Target.TileHeight));

			if (IsOccupied(cell.X, cell.Y) && _selectedCells.Add(cell))
				_selectBoxes.Add(new Rectangle(cell.X, cell.Y, 1, 1));
		}

		/// <summary>Share of <paramref name="item"/>'s area that <paramref name="box"/> covers, 0 to 1.</summary>
		public static float Coverage(RectangleF item, RectangleF box)
		{
			var w = Math.Min(item.Right, box.Right) - Math.Max(item.Left, box.Left);
			var h = Math.Min(item.Bottom, box.Bottom) - Math.Max(item.Top, box.Top);

			if (w <= 0f || h <= 0f || item.Width <= 0f || item.Height <= 0f)
				return 0f;

			return w * h / (item.Width * item.Height);
		}

		/// <summary>Selects occupied cells in a cell-space box; empty holes never erase destination tiles.</summary>
		public void SelectRegion(Rectangle box, bool additive = false)
		{
			if (!additive) ClearTileSelection();
			if (!RegionHasTiles(box)) return;
			foreach (var (x, y, _) in Target.EnumerateTiles())
				if (box.Contains(x, y)) _selectedCells.Add(new Point(x, y));
			foreach (var (x, y) in Target.EnumerateCollision())
				if (box.Contains(x, y)) _selectedCells.Add(new Point(x, y));
			_selectBoxes.Add(box);
		}

		private bool RegionHasTiles(Rectangle box)
		{
			if (Target?.Entity == null)
				return false;
			foreach (var (x, y, _) in Target.EnumerateTiles())
				if (box.Contains(x, y)) return true;
			foreach (var (x, y) in Target.EnumerateCollision())
				if (box.Contains(x, y)) return true;
			return false;
		}

		/// <summary>With cells selected the drag steps by whole cells and free tiles follow; free tiles alone step by the snap.</summary>
		private void UpdateSelectionDrag(Vector2 local, Point cell)
		{
			var byCell = HasTileSelection;
			var offset = byCell
				? new Point(cell.X - _moveGrabCell.X, cell.Y - _moveGrabCell.Y)
				: new Point(SnapPixel(local.X - _moveGrabLocal.X), SnapPixel(local.Y - _moveGrabLocal.Y));

			DrawSelectionOutlines(offset, MoveColor);

			if (!Input.LeftMouseButtonReleased)
				return;

			_isMovingSelection = false;

			if (offset == Point.Zero)
				return;

			if (byCell)
				MoveSelection(offset);
			else
				MoveFreeSelection(offset);
		}

		/// <summary>Arrow-key step: one cell, or the snap step when only free tiles are selected. <paramref name="big"/> makes it four.</summary>
		public bool NudgeSelection(int dx, int dy, bool big = false)
		{
			var step = big ? 4 : 1;

			return HasTileSelection
				? MoveSelection(new Point(dx * step, dy * step))
				: MoveFreeSelection(new Point(dx * step * FreeSnap, dy * step * FreeSnap));
		}

		#endregion

		#region Move, rotate, delete

		/// <summary>
		/// Lifts every selected cell and writes it back shifted by <paramref name="offset"/> cells; selected free tiles
		/// move the same distance in pixels. One undo step.
		/// </summary>
		public bool MoveSelection(Point offset)
		{
			if (Target?.Entity == null || offset == Point.Zero || !HasTileSelection)
				return false;

			var cells = new List<Point>(_selectedCells);
			foreach (var cell in cells)
			{
				var destination = new Point(cell.X + offset.X, cell.Y + offset.Y);
				if (!IsCellSelected(destination) && IsOccupied(destination.X, destination.Y))
				{
					SelectionMessage = "Move blocked: destination contains tiles or collision on this layer.";
					return false;
				}
			}
			SelectionMessage = null;
			var oldBoxes = new List<Rectangle>(_selectBoxes);
			var before = new List<TileRegionUndoAction.CellState>();
			var after = new List<TileRegionUndoAction.CellState>();
			var touched = new HashSet<long>();

			// Snapshot sources and destinations before writing anything, or a move onto overlapping cells
			// would record state we have already clobbered.
			var lifted = new List<TileRegionUndoAction.CellState>();

			foreach (var cell in cells)
			{
				lifted.Add(Snapshot(cell.X, cell.Y));

				if (touched.Add(CellKey(cell.X, cell.Y)))
					before.Add(Snapshot(cell.X, cell.Y));
			}

			foreach (var cell in cells)
			{
				var dx = cell.X + offset.X;
				var dy = cell.Y + offset.Y;

				if (touched.Add(CellKey(dx, dy)))
					before.Add(Snapshot(dx, dy));
			}

			// Clear the sources first so a partial overlap does not erase what we just wrote.
			foreach (var cell in cells)
				WriteCell(cell.X, cell.Y, Array.Empty<int>(), 0, false);

			foreach (var state in lifted)
				WriteCell(state.X + offset.X, state.Y + offset.Y, state.Stack, state.Orientation, state.Solid);

			foreach (var key in touched)
				after.Add(Snapshot((int)(key >> 32), (int)(uint)key));

			if (Target.AutoBuildColliders) Target.RebuildColliders();

			for (var i = 0; i < _selectBoxes.Count; i++)
			{
				var box = _selectBoxes[i];
				_selectBoxes[i] = new Rectangle(box.X + offset.X, box.Y + offset.Y, box.Width, box.Height);
			}
			_selectedCells.Clear();
			foreach (var cell in cells) _selectedCells.Add(new Point(cell.X + offset.X, cell.Y + offset.Y));

			var description = $"Move {cells.Count + SelectedFreeTileCount} tiles";
			var region = new TileRegionUndoAction(Target, before, after, description,
				RestoreCells(cells, oldBoxes, new List<Point>(_selectedCells), new List<Rectangle>(_selectBoxes)));

			EditorChangeTracker.IEditorAction free = null;
			if (HasFreeSelection)
			{
				ShiftFreeSelection(new Point(offset.X * Target.TileWidth, offset.Y * Target.TileHeight));
				free = MakeFreeUndo(description, RestoreFree(new List<int>(_freeSelected), new List<int>(_freeSelected)));
			}

			PushSelectionUndo(region, free, description);
			return true;
		}

		/// <summary>
		/// Rotates the selected block 90° about its own centre, exactly as turning the whole bounding box would:
		/// a W x H block becomes H x W, re-centred on the same point. Each tile's own orientation turns with it, and
		/// selected free tiles turn about the same centre. Free tiles alone turn about the centre of their bounds.
		/// </summary>
		public void RotateSelection(int quarterTurns)
		{
			var turns = ((quarterTurns % 4) + 4) % 4;

			if (Target?.Entity == null || turns == 0)
				return;

			if (!HasTileSelection)
			{
				RotateFreeSelection(quarterTurns);
				return;
			}

			if (_selectBoxes.Count == 0)
				return;

			var bounds = SelectionBounds();

			// A quarter turn swaps the box's dimensions; keeping the centre fixed is what makes it rotate in place.
			var rotatedWidth = turns % 2 == 1 ? bounds.Height : bounds.Width;
			var rotatedHeight = turns % 2 == 1 ? bounds.Width : bounds.Height;
			var originX = bounds.X + (bounds.Width - rotatedWidth) / 2;
			var originY = bounds.Y + (bounds.Height - rotatedHeight) / 2;

			Point Map(int x, int y)
			{
				var local = RotateLocal(new Point(x - bounds.X, y - bounds.Y), bounds.Width, bounds.Height, turns);
				return new Point(originX + local.X, originY + local.Y);
			}

			var cells = new List<Point>(_selectedCells);
			var lifted = new List<TileRegionUndoAction.CellState>();
			foreach (var cell in cells)
			{
				var destination = Map(cell.X, cell.Y);
				if (!IsCellSelected(destination) && IsOccupied(destination.X, destination.Y))
				{
					SelectionMessage = "Rotate blocked: destination contains tiles or collision on this layer.";
					return;
				}
			}
			SelectionMessage = null;
			var oldBoxes = new List<Rectangle>(_selectBoxes);

			foreach (var cell in cells)
				lifted.Add(Snapshot(cell.X, cell.Y));

			var before = new List<TileRegionUndoAction.CellState>();
			var touched = new HashSet<long>();

			foreach (var cell in cells)
			{
				if (touched.Add(CellKey(cell.X, cell.Y)))
					before.Add(Snapshot(cell.X, cell.Y));
			}

			var rotated = new List<TileRegionUndoAction.CellState>();

			foreach (var state in lifted)
			{
				var target = Map(state.X, state.Y);

				if (touched.Add(CellKey(target.X, target.Y)))
					before.Add(Snapshot(target.X, target.Y));

				rotated.Add(new TileRegionUndoAction.CellState(
					target.X, target.Y, state.Stack, Turned(state.Orientation, turns), state.Solid));
			}

			foreach (var cell in cells)
				WriteCell(cell.X, cell.Y, Array.Empty<int>(), 0, false);

			foreach (var state in rotated)
				WriteCell(state.X, state.Y, state.Stack, state.Orientation, state.Solid);

			// The boxes must follow the tiles, or the next rotate would only pick up whatever still fell inside
			// the old bounds and the selection would shrink away.
			for (var i = 0; i < _selectBoxes.Count; i++)
			{
				var box = _selectBoxes[i];
				var a = Map(box.X, box.Y);
				var b = Map(box.X + box.Width - 1, box.Y + box.Height - 1);

				_selectBoxes[i] = new Rectangle(
					Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
					Math.Abs(a.X - b.X) + 1, Math.Abs(a.Y - b.Y) + 1);
			}

			var after = new List<TileRegionUndoAction.CellState>();
			foreach (var key in touched)
				after.Add(Snapshot((int)(key >> 32), (int)(uint)key));

			if (Target.AutoBuildColliders) Target.RebuildColliders();

			var description = $"Rotate {cells.Count + SelectedFreeTileCount} tiles";
			_selectedCells.Clear();
			foreach (var cell in cells) _selectedCells.Add(Map(cell.X, cell.Y));

			var region = new TileRegionUndoAction(Target, before, after, description,
				RestoreCells(cells, oldBoxes, new List<Point>(_selectedCells), new List<Rectangle>(_selectBoxes)));

			EditorChangeTracker.IEditorAction free = null;
			if (HasFreeSelection)
			{
				// A free tile is a unit cell at a fractional cell position, so the block's own mapping places it.
				double tw = Target.TileWidth, th = Target.TileHeight;

				foreach (var index in _freeSelected)
				{
					var tile = Target.GetFreeTile(index);
					double lx = tile.X / tw - bounds.X, ly = tile.Y / th - bounds.Y;

					var (rx, ry) = turns switch
					{
						1 => (bounds.Height - 1 - ly, lx),
						2 => (bounds.Width - 1 - lx, bounds.Height - 1 - ly),
						_ => (ly, bounds.Width - 1 - lx),
					};

					var turned = new FreeTile(
						ClampPixel(Math.Round((originX + rx) * tw)), ClampPixel(Math.Round((originY + ry) * th)),
						tile.Tile, Turned(tile.Orientation, turns), tile.Solid);

					Target.SetFreeTile(index, turned);
					_freeOps.Add(Op.Replace(index, tile, turned));
				}

				free = MakeFreeUndo(description, RestoreFree(new List<int>(_freeSelected), new List<int>(_freeSelected)));
			}

			PushSelectionUndo(region, free, description);
		}

		private static byte Turned(byte orientation, int turns) => TilemapRenderer.MakeOrientation(
			(orientation & TilemapRenderer.OrientRotationMask) + turns,
			(orientation & TilemapRenderer.OrientFlipX) != 0,
			(orientation & TilemapRenderer.OrientFlipY) != 0);

		/// <summary>Maps a cell inside a W x H block to its position after <paramref name="turns"/> quarter turns.</summary>
		private static Point RotateLocal(Point local, int width, int height, int turns) => turns switch
		{
			1 => new Point(height - 1 - local.Y, local.X),
			2 => new Point(width - 1 - local.X, height - 1 - local.Y),
			3 => new Point(local.Y, width - 1 - local.X),
			_ => local,
		};

		/// <summary>Clears every selected cell (tiles and collision) and removes every selected free tile, as one undo step.</summary>
		public void DeleteSelection() => DeleteSelection("Delete");

		private void DeleteSelection(string verb)
		{
			if (Target?.Entity == null || !HasAnySelection)
				return;

			var cells = new List<Point>(_selectedCells);
			var freeCount = SelectedFreeTileCount;
			var description = $"{verb} {cells.Count + freeCount} tiles";
			var before = new List<TileRegionUndoAction.CellState>();
			var changed = false;

			foreach (var cell in cells)
			{
				var state = Snapshot(cell.X, cell.Y);
				before.Add(state);

				if (state.Stack.Length > 0 || state.Solid)
					changed = true;
			}

			// Deleting an already-empty region would otherwise push a no-op undo entry.
			EditorChangeTracker.IEditorAction region = null;
			if (changed)
			{
				foreach (var cell in cells)
					WriteCell(cell.X, cell.Y, Array.Empty<int>(), 0, false);

				var after = new List<TileRegionUndoAction.CellState>();
				foreach (var cell in cells)
					after.Add(Snapshot(cell.X, cell.Y));

				if (Target.AutoBuildColliders) Target.RebuildColliders();

				region = new TileRegionUndoAction(Target, before, after, description,
					RestoreCells(cells, new List<Rectangle>(_selectBoxes), null, null));
			}

			EditorChangeTracker.IEditorAction free = null;
			if (freeCount > 0)
			{
				// Highest index first, so the lower indices stay valid and undo re-inserts them in order.
				for (var i = _freeSelected.Count - 1; i >= 0; i--)
				{
					var index = _freeSelected[i];
					_freeOps.Add(Op.Remove(index, Target.GetFreeTile(index)));
					Target.RemoveFreeTileAt(index);
				}

				free = MakeFreeUndo(description, RestoreFree(new List<int>(_freeSelected), null));
			}

			if (region == null && free == null)
				return;

			PushSelectionUndo(region, free, description);
			ClearTileSelection();
		}

		private Rectangle SelectionBounds()
		{
			int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;

			foreach (var box in _selectBoxes)
			{
				minX = Math.Min(minX, box.X);
				minY = Math.Min(minY, box.Y);
				maxX = Math.Max(maxX, box.X + box.Width - 1);
				maxY = Math.Max(maxY, box.Y + box.Height - 1);
			}

			return new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
		}

		private TileRegionUndoAction.CellState Snapshot(int x, int y) => new(
			x, y, Target.GetCellStack(x, y), Target.GetOrientation(x, y), Target.GetCollision(x, y));

		private void WriteCell(int x, int y, int[] stack, byte orientation, bool solid)
		{
			Target.SetCellStack(x, y, stack);
			Target.SetOrientation(x, y, orientation);
			Target.SetCollision(x, y, solid);
		}

		#endregion

		#region Undo plumbing

		// Selection to bring back after undo and after redo. A null list leaves nothing selected.
		private Action<bool> RestoreCells(List<Point> undoCells, List<Rectangle> undoBoxes,
			List<Point> redoCells, List<Rectangle> redoBoxes)
		{
			var map = Target;
			return redo =>
			{
				if (!ReferenceEquals(Target, map)) return;
				CancelSelectionGesture();
				_floating = null;
				_selectedCells.Clear();
				_selectBoxes.Clear();

				var cells = redo ? redoCells : undoCells;
				var boxes = redo ? redoBoxes : undoBoxes;
				if (cells == null) return;

				_selectedCells.UnionWith(cells);
				_selectBoxes.AddRange(boxes);
			};
		}

		private Action<bool> RestoreFree(List<int> undoIndices, List<int> redoIndices)
		{
			var map = Target;
			return redo =>
			{
				if (!ReferenceEquals(Target, map)) return;
				CancelSelectionGesture();
				_floating = null;
				_freeSelected.Clear();

				var indices = redo ? redoIndices : undoIndices;
				if (indices != null)
					_freeSelected.AddRange(indices);

				_freeSelectedRevision = map.FreeTileRevision;
			};
		}

		// The grid part and the free part of one edit, pushed as a single undo step. Either may be null.
		private void PushSelectionUndo(EditorChangeTracker.IEditorAction cells, EditorChangeTracker.IEditorAction free,
			string description)
		{
			var action = cells != null && free != null
				? new CompositeUndoAction(new List<EditorChangeTracker.IEditorAction> { cells, free }, description)
				: cells ?? free;

			if (action != null)
				EditorChangeTracker.PushUndo(action, Target.Entity, description);
		}

		#endregion

		#region Hotkeys and overlays

		/// <summary>
		/// The tile clipboard and nudge keys fire only with the tile cursor on and the game view or the palette focused.
		/// The Scene Graph and the Asset Browser each need their own window focused, so one key press never reaches two.
		/// </summary>
		public static bool ClipboardKeysActive(bool editMode, bool tileCursor, bool gameViewFocused, bool paletteFocused,
			bool typing) => editMode && tileCursor && (gameViewFocused || paletteFocused) && !typing;

		/// <summary>Delete, and with <paramref name="clipboardKeys"/> copy, cut, paste and duplicate. Arrows nudge with <paramref name="nudgeKeys"/>.</summary>
		public void UpdateSelectionHotkeys(bool clipboardKeys = false, bool nudgeKeys = false)
		{
			// Only WantTextInput: WantCaptureKeyboard is true whenever any editor window has focus.
			if (ImGui.GetIO().WantTextInput)
				return;

			if (clipboardKeys && EditorHotkeys.Pressed(EditorHotkeys.TilePaste))
				BeginPaste();

			if (Tool != TileTool.Select || !HasAnySelection)
				return;

			if (clipboardKeys)
			{
				if (EditorHotkeys.Pressed(EditorHotkeys.TileCopy)) CopySelection();
				else if (EditorHotkeys.Pressed(EditorHotkeys.TileCut)) CutSelection();
				else if (EditorHotkeys.Pressed(EditorHotkeys.TileDuplicate)) DuplicateSelection();
			}

			if (ImGui.IsKeyPressed(ImGuiKey.Delete, false) || ImGui.IsKeyPressed(ImGuiKey.Backspace, false))
			{
				DeleteSelection();
				return;
			}

			var io = ImGui.GetIO();
			if (!nudgeKeys || io.KeyCtrl || io.KeySuper || io.KeyAlt)
				return;

			var dx = (ImGui.IsKeyPressed(ImGuiKey.RightArrow) ? 1 : 0) - (ImGui.IsKeyPressed(ImGuiKey.LeftArrow) ? 1 : 0);
			var dy = (ImGui.IsKeyPressed(ImGuiKey.DownArrow) ? 1 : 0) - (ImGui.IsKeyPressed(ImGuiKey.UpArrow) ? 1 : 0);

			if (dx != 0 || dy != 0)
				NudgeSelection(dx, dy, io.KeyShift);
		}

		/// <summary>Outlines the selection shifted by a drag offset: cells for a grid selection, pixels for free tiles alone.</summary>
		private void DrawSelectionOutlines(Point offset, Color color)
		{
			if (Target?.Entity == null)
				return;

			var byCell = HasTileSelection;
			var pixels = byCell ? new Point(offset.X * Target.TileWidth, offset.Y * Target.TileHeight) : offset;

			if (_selectedCells.Count > MaxOutlinedItems)
			{
				var bounds = SelectionBounds();
				DrawCellOutline(bounds.X + offset.X, bounds.Y + offset.Y, bounds.Width, bounds.Height, color);
			}
			else
			{
				foreach (var cell in _selectedCells)
					DrawCellOutline(cell.X + offset.X, cell.Y + offset.Y, 1, 1, color);
			}

			if (_freeSelected.Count == 0)
				return;

			var outlineEach = _freeSelected.Count <= MaxOutlinedItems;
			var ghost = offset != Point.Zero && _freeSelected.Count <= MaxGhostTiles;
			var all = default(RectangleF);
			_freeGhost.Clear();

			for (var i = 0; i < _freeSelected.Count; i++)
			{
				var tile = Target.GetFreeTile(_freeSelected[i]);
				var moved = tile.WithPosition(tile.X + pixels.X, tile.Y + pixels.Y);
				var rect = Target.GetFreeTileRect(moved);

				if (outlineEach)
					DrawLocalRect(rect, color);
				else
					all = i == 0 ? rect : RectangleF.Union(all, rect);

				if (ghost)
					_freeGhost.Add(moved);
			}

			if (!outlineEach)
				DrawLocalRect(all, color);

			if (ghost)
				Target.ShowFreeTileGhost(_freeGhost, Color.White * 0.6f);
		}

		#endregion
	}
}
