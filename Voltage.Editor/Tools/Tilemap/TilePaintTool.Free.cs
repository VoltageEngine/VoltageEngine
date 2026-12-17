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
		public const int MaxFreeSnap = 256;

		private static readonly Color EraseColor = new(1f, 0.35f, 0.35f, 0.9f);
		private static readonly Color SelectColor = new(0.3f, 0.8f, 1f, 0.9f);
		private static readonly Color MoveColor = new(0.4f, 1f, 0.5f, 0.9f);

		private bool _freePlacement;

		/// <summary>Brush, eraser, picker and collision work on off-grid tiles at pixel positions instead of cells. Select always takes both.</summary>
		public bool FreePlacement
		{
			get => _freePlacement;
			set
			{
				if (_freePlacement == value)
					return;

				CommitPendingStroke();
				_freePlacement = value;
			}
		}

		private int _freeSnap = 1;

		/// <summary>Pixel step free tiles snap to while placing and moving, 1 to <see cref="MaxFreeSnap"/>.</summary>
		public int FreeSnap
		{
			get => _freeSnap;
			set => _freeSnap = Math.Clamp(value, 1, MaxFreeSnap);
		}

		private readonly List<Op> _freeOps = new();
		private readonly List<FreeTile> _freeGhost = new();
		private bool _isFreeStroking;
		private bool _freeStrokeErases;
		private bool _freeStrokeCollision;
		private Point _freeStrokeAnchor;
		private Point _freeLastStamp;
		private RectangleF _freeEraseGuard;

		// Ascending indices into the target's free tiles, valid while its FreeTileRevision still matches.
		private readonly List<int> _freeSelected = new();
		private readonly List<int> _freeScratch = new();
		private int _freeSelectedRevision;

		public bool HasFreeSelection
		{
			get
			{
				ValidateFreeSelection();
				return _freeSelected.Count > 0;
			}
		}

		public int SelectedFreeTileCount => HasFreeSelection ? _freeSelected.Count : 0;

		/// <summary>Toggles free placement and stacking from their hotkeys. Tile Palette category, like the orientation keys.</summary>
		public void UpdateModeHotkeys()
		{
			if (ImGui.GetIO().WantTextInput)
				return;

			if (EditorHotkeys.Pressed(EditorHotkeys.TileFreePlacement))
				FreePlacement = !FreePlacement;

			if (EditorHotkeys.Pressed(EditorHotkeys.TileStackWhileDragging))
				StackWhileDragging = !StackWhileDragging;
		}

		private bool UsesFreePlacement => FreePlacement &&
			(Tool is TileTool.Brush or TileTool.Eraser or TileTool.Picker);

		private void UpdateFree(Vector2 worldMouse, Point cell, bool eraseModifier)
		{
			var local = ToLocal(worldMouse);

			switch (Tool)
			{
				case TileTool.Picker:
					UpdateFreePicker(local, cell);
					break;

				case TileTool.Eraser:
					UpdateFreeErase(local);
					break;

				default:
					if (eraseModifier || _isFreeStroking && _freeStrokeErases)
						UpdateFreeErase(local);
					else
						UpdateFreeBrush(local);
					break;
			}
		}

		#region Brush, eraser, picker

		private void UpdateFreeBrush(Vector2 local)
		{
			if (!HasSelection)
			{
				DrawLocalRect(new RectangleF(local.X - 1f, local.Y - 1f, 2f, 2f), HighlightColor);
				return;
			}

			var stride = StampStride();
			var anchor = new Point(SnapPixel(local.X - stride.X * 0.5f), SnapPixel(local.Y - stride.Y * 0.5f));

			// Like the grid brush, a drag steps by the whole stamp unless stacking is on.
			if (_isFreeStroking && !StackWhileDragging)
			{
				anchor = new Point(
					ClampPixel(_freeStrokeAnchor.X + Math.Floor((local.X - _freeStrokeAnchor.X) / (double)stride.X) * stride.X),
					ClampPixel(_freeStrokeAnchor.Y + Math.Floor((local.Y - _freeStrokeAnchor.Y) / (double)stride.Y) * stride.Y));
			}

			BuildStamp(anchor, _freeGhost);
			if (Target?.Entity != null)
				Target.ShowFreeTileGhost(_freeGhost, Color.White * 0.6f);

			DrawLocalRect(new RectangleF(anchor.X, anchor.Y, stride.X, stride.Y), HighlightColor);

			if (Input.LeftMouseButtonPressed)
			{
				if (!EnsurePaintTarget())
					return;

				BeginFreeStroke(erases: false, collision: false);
				_freeStrokeAnchor = anchor;
				StampFree(anchor);
			}
			else if (Input.LeftMouseButtonDown && _isFreeStroking && anchor != _freeLastStamp)
			{
				StampFree(anchor);
			}

			if (Input.LeftMouseButtonReleased && _isFreeStroking)
				CommitFreeStroke();
		}

		/// <summary>Pixel size of the oriented stamp, one tile when nothing is picked.</summary>
		private Point StampStride() => new(
			Math.Max(1, SelectionWidth) * Math.Max(1, GridTileWidth),
			Math.Max(1, SelectionHeight) * Math.Max(1, GridTileHeight));

		/// <summary>The stamp's tiles with their top-left at <paramref name="anchor"/>, skipping holes, erase cells and fully transparent tiles.</summary>
		private void BuildStamp(Point anchor, List<FreeTile> into)
		{
			into.Clear();
			var tileset = Target?.Entity != null ? Target.ResolvedTileset : null;
			var tw = GridTileWidth;
			var th = GridTileHeight;

			for (var y = 0; y < SelectionHeight; y++)
			{
				for (var x = 0; x < SelectionWidth; x++)
				{
					var tile = Selection[y * SelectionWidth + x];
					if (tile < 0 || tileset?.IsBlank(tile) == true)
						continue;

					into.Add(new FreeTile(ClampPixel((long)anchor.X + x * tw), ClampPixel((long)anchor.Y + y * th), tile, CurrentOrientation));
				}
			}
		}

		private void StampFree(Point anchor)
		{
			_freeLastStamp = anchor;
			BuildStamp(anchor, _freeGhost);

			foreach (var tile in _freeGhost)
			{
				// Re-stamping the exact same tile in the same spot would only pile up invisible duplicates.
				if (Target.IndexOfFreeTile(tile.X, tile.Y, tile.Tile, tile.Orientation) >= 0)
					continue;

				var index = Target.AddFreeTile(tile);
				_freeOps.Add(Op.Insert(index, tile));
			}
		}

		/// <summary>Removes the topmost free tile under the cursor, then waits for the cursor to leave it so a drag does not eat a whole stack.</summary>
		private void UpdateFreeErase(Vector2 local)
		{
			var hit = Target?.Entity != null ? Target.FindFreeTileAt(local) : -1;
			if (hit >= 0)
				DrawLocalRect(Target.GetFreeTileRect(Target.GetFreeTile(hit)), EraseColor);
			else
				DrawLocalRect(new RectangleF(local.X - 1f, local.Y - 1f, 2f, 2f), EraseColor);

			var pressed = Input.LeftMouseButtonPressed || Input.RightMouseButtonPressed;
			var down = Input.LeftMouseButtonDown || Input.RightMouseButtonDown;
			var released = Input.LeftMouseButtonReleased || Input.RightMouseButtonReleased;

			if (pressed && Target?.Entity != null)
				BeginFreeStroke(erases: true, collision: false);

			if ((pressed || down) && _isFreeStroking && !_freeEraseGuard.Contains(local))
			{
				_freeEraseGuard = default;

				if (hit >= 0)
				{
					var tile = Target.GetFreeTile(hit);
					_freeEraseGuard = Target.GetFreeTileRect(tile);
					Target.RemoveFreeTileAt(hit);
					_freeOps.Add(Op.Remove(hit, tile));
				}
			}

			if (released && _isFreeStroking)
				CommitFreeStroke();
		}

		/// <summary>Picks the topmost free tile under the cursor, falling back to the grid tile in that cell.</summary>
		private void UpdateFreePicker(Vector2 local, Point cell)
		{
			var hit = Target?.Entity != null ? Target.FindFreeTileAt(local) : -1;
			if (hit >= 0)
				DrawLocalRect(Target.GetFreeTileRect(Target.GetFreeTile(hit)), HighlightColor);
			else
				DrawCellOutline(cell.X, cell.Y, 1, 1, HighlightColor);

			if (!Input.LeftMouseButtonPressed)
				return;

			if (hit < 0)
			{
				PickTile(cell);
				return;
			}

			SetSingleSelection(Target.GetFreeTile(hit).Tile);
			Tool = TileTool.Brush;
		}

		/// <summary>In Collision mode the brush turns collision on for each free tile it passes over, the eraser turns it off.</summary>
		private void UpdateFreeCollision(Vector2 worldMouse, bool eraseModifier)
		{
			var local = ToLocal(worldMouse);
			var erase = Tool == TileTool.Eraser || eraseModifier;
			var hit = Target?.Entity != null ? Target.FindFreeTileAt(local) : -1;

			if (hit >= 0)
				DrawLocalRect(Target.GetFreeTileRect(Target.GetFreeTile(hit)), erase ? EraseColor : HighlightColor);

			var pressed = Input.LeftMouseButtonPressed || (erase && Input.RightMouseButtonPressed);
			var down = Input.LeftMouseButtonDown || (erase && Input.RightMouseButtonDown);
			var released = Input.LeftMouseButtonReleased || Input.RightMouseButtonReleased;

			if (pressed && Target?.Entity != null)
				BeginFreeStroke(erase, collision: true);

			if ((pressed || down) && _isFreeStroking && hit >= 0)
			{
				var before = Target.GetFreeTile(hit);
				if (before.Solid == erase)
				{
					var after = before.WithSolid(!erase);
					Target.SetFreeTile(hit, after);
					_freeOps.Add(Op.Replace(hit, before, after));
				}
			}

			if (released && _isFreeStroking)
				CommitFreeStroke();
		}

		#endregion

		#region Stroke bookkeeping

		private void BeginFreeStroke(bool erases, bool collision)
		{
			CommitPendingFreeStroke();
			_isFreeStroking = true;
			_freeStrokeErases = erases;
			_freeStrokeCollision = collision;
			_freeEraseGuard = default;
			_freeOps.Clear();
		}

		/// <summary>Records an in-flight free stroke now: its ops hold list indices, which any other edit would shift.</summary>
		public void CommitPendingFreeStroke()
		{
			if (_isFreeStroking)
				CommitFreeStroke();
		}

		private void CommitFreeStroke()
		{
			_isFreeStroking = false;

			if (_freeOps.Count == 0 || Target?.Entity == null)
			{
				_freeOps.Clear();
				return;
			}

			var count = _freeOps.Count;
			var noun = $"{count} free tile{(count == 1 ? "" : "s")}";
			var description = _freeStrokeCollision
				? (_freeStrokeErases ? "Clear collision on " : "Set collision on ") + noun
				: (_freeStrokeErases ? "Erase " : "Place ") + noun;

			PushFreeUndo(description, null);
		}

		/// <summary>Escape: undoes the in-flight free stroke without recording it.</summary>
		private void RollBackFreeStroke()
		{
			if (_isFreeStroking && Target?.Entity != null)
			{
				for (var i = _freeOps.Count - 1; i >= 0; i--)
					FreeTileUndoAction.Revert(Target, _freeOps[i]);

				FreeTileUndoAction.Finish(Target, _freeOps);
			}

			_freeOps.Clear();
			_isFreeStroking = false;
		}

		private void AbandonFreeStroke()
		{
			_freeOps.Clear();
			_isFreeStroking = false;
		}

		// Wraps _freeOps (already applied) as an undo action and empties the list. restore: reselects after undo (false) and redo (true).
		private FreeTileUndoAction MakeFreeUndo(string description, Action<bool> restore)
		{
			FreeTileUndoAction.Finish(Target, _freeOps);
			var action = new FreeTileUndoAction(Target, _freeOps, description, restore);
			_freeOps.Clear();
			return action;
		}

		private void PushFreeUndo(string description, Action<bool> restore) =>
			EditorChangeTracker.PushUndo(MakeFreeUndo(description, restore), Target.Entity, description);

		#endregion

		#region Selection

		private void ValidateFreeSelection()
		{
			if (_freeSelected.Count > 0 && (Target?.Entity == null || Target.FreeTileRevision != _freeSelectedRevision))
				_freeSelected.Clear();
		}

		private void ClearFreeSelection() => _freeSelected.Clear();

		private bool IsFreeSelected(int index) => _freeSelected.BinarySearch(index) >= 0;

		/// <summary>True when the cursor is over a selected free tile, so a click there drags the selection instead of picking a layer.</summary>
		private bool IsOverFreeSelection(Vector2 worldMouse)
		{
			if (!HasFreeSelection)
				return false;

			var hit = Target.FindFreeTileAt(ToLocal(worldMouse));
			return hit >= 0 && IsFreeSelected(hit);
		}

		/// <summary>
		/// Selects the free tiles a layer-local pixel box covers by at least <paramref name="minCoverage"/> of their area
		/// (0 = any overlap). A box under a pixel across selects only the topmost tile there.
		/// </summary>
		public void SelectFreeRegion(RectangleF box, bool additive = false, float minCoverage = 0f)
		{
			ValidateFreeSelection();
			if (!additive)
				_freeSelected.Clear();

			if (Target?.Entity == null)
				return;

			_freeScratch.Clear();
			if (box.Width < 1f && box.Height < 1f)
			{
				var hit = Target.FindFreeTileAt(box.Location);
				if (hit >= 0)
					_freeScratch.Add(hit);
			}
			else
			{
				Target.FindFreeTiles(box, _freeScratch);
			}

			// A click has no area to cover, so it always takes its hit.
			var byCoverage = minCoverage > 0f && (box.Width >= 1f || box.Height >= 1f);

			foreach (var index in _freeScratch)
			{
				if (byCoverage && Coverage(Target.GetFreeTileRect(Target.GetFreeTile(index)), box) < minCoverage)
					continue;

				var at = _freeSelected.BinarySearch(index);
				if (at < 0)
					_freeSelected.Insert(~at, index);
			}

			_freeSelectedRevision = Target.FreeTileRevision;
		}

		/// <summary>Moves every selected free tile by a pixel offset, as one undo step.</summary>
		public bool MoveFreeSelection(Point offset)
		{
			if (offset == Point.Zero || !HasFreeSelection)
				return false;

			ShiftFreeSelection(offset);
			PushFreeUndo($"Move {_freeSelected.Count} free tiles", RestoreFree(new List<int>(_freeSelected), new List<int>(_freeSelected)));
			return true;
		}

		// Moves the selected free tiles and records the ops; the caller wraps them in an undo step.
		private void ShiftFreeSelection(Point offset)
		{
			foreach (var index in _freeSelected)
			{
				var before = Target.GetFreeTile(index);
				var after = before.WithPosition(ClampPixel((long)before.X + offset.X), ClampPixel((long)before.Y + offset.Y));
				Target.SetFreeTile(index, after);
				_freeOps.Add(Op.Replace(index, before, after));
			}
		}

		/// <summary>Turns the selected free tiles about the centre of their bounds, each tile turning with them.</summary>
		public void RotateFreeSelection(int quarterTurns)
		{
			var turns = ((quarterTurns % 4) + 4) % 4;
			if (turns == 0 || !HasFreeSelection)
				return;

			var bounds = Target.GetFreeTileRect(Target.GetFreeTile(_freeSelected[0]));
			foreach (var index in _freeSelected)
				bounds = RectangleF.Union(bounds, Target.GetFreeTileRect(Target.GetFreeTile(index)));

			// Turning each tile's centre about the bounds' centre equals turning its top-left about this whole-pixel
			// point, which keeps positions whole and makes a turn and its opposite cancel exactly.
			var pivotX = (long)Math.Round(bounds.Center.X - Target.TileWidth * 0.5f);
			var pivotY = (long)Math.Round(bounds.Center.Y - Target.TileHeight * 0.5f);

			foreach (var index in _freeSelected)
			{
				var before = Target.GetFreeTile(index);
				long dx = before.X - pivotX, dy = before.Y - pivotY;

				// A quarter turn maps (x, y) to (-y, x), the way the renderer turns a tile.
				for (var i = 0; i < turns; i++)
					(dx, dy) = (-dy, dx);

				var orientation = TilemapRenderer.MakeOrientation(
					(before.Orientation & TilemapRenderer.OrientRotationMask) + turns,
					(before.Orientation & TilemapRenderer.OrientFlipX) != 0,
					(before.Orientation & TilemapRenderer.OrientFlipY) != 0);

				var after = new FreeTile(ClampPixel(pivotX + dx), ClampPixel(pivotY + dy), before.Tile, orientation,
					before.Solid);
				Target.SetFreeTile(index, after);
				_freeOps.Add(Op.Replace(index, before, after));
			}

			PushFreeUndo($"Rotate {_freeSelected.Count} free tiles", RestoreFree(new List<int>(_freeSelected), new List<int>(_freeSelected)));
		}

		/// <summary>Removes the selection. Same as <see cref="DeleteSelection()"/>, kept for callers that only deal in free tiles.</summary>
		public void DeleteFreeSelection() => DeleteSelection();

		#endregion

		#region Space helpers

		private Vector2 ToLocal(Vector2 world) => Target?.Entity != null ? Target.WorldToLocalTileSpace(world) : world;

		private Vector2 ToWorld(Vector2 local) => Target?.Entity != null ? Target.LocalTileSpaceToWorld(local) : local;

		/// <summary>Rounds a layer-local pixel value to the nearest multiple of the snap step.</summary>
		private int SnapPixel(float value)
		{
			return ClampPixel(Math.Round(value / FreeSnap) * FreeSnap);
		}

		private static int ClampPixel(double value) =>
			double.IsNaN(value) ? 0 : (int)Math.Clamp(value, -TilemapRenderer.MaxFreeTilePixel, TilemapRenderer.MaxFreeTilePixel);

		private static RectangleF LocalBox(Vector2 a, Vector2 b) => new(
			Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

		/// <summary>Outlines a layer-local pixel rectangle, following the layer's rotation and scale.</summary>
		private void DrawLocalRect(RectangleF rect, Color color)
		{
			var thickness = WorldThickness(HighlightThickness, Core.Scene?.Camera?.RawZoom ?? 1f);
			var a = ToWorld(new Vector2(rect.Left, rect.Top));
			var b = ToWorld(new Vector2(rect.Right, rect.Top));
			var c = ToWorld(new Vector2(rect.Right, rect.Bottom));
			var d = ToWorld(new Vector2(rect.Left, rect.Bottom));

			Debug.DrawLine(a, b, color, thickness, 0f);
			Debug.DrawLine(b, c, color, thickness, 0f);
			Debug.DrawLine(c, d, color, thickness, 0f);
			Debug.DrawLine(d, a, color, thickness, 0f);
		}

		/// <summary>Draws the colliders solid free tiles will get: boxes, slopes, custom polygons and circles.</summary>
		private void DrawFreeCollisionOverlay()
		{
			if (Target?.Entity == null || Target.FreeTileCount == 0)
				return;

			var thickness = WorldThickness(HighlightThickness, Core.Scene?.Camera?.RawZoom ?? 1f);

			foreach (var shape in Target.GetFreeTileShapes())
			{
				if (shape.Points != null)
				{
					for (var i = 0; i < shape.Points.Length; i++)
					{
						var from = ToWorld(shape.Points[i]);
						var to = ToWorld(shape.Points[(i + 1) % shape.Points.Length]);
						Debug.DrawLine(from, to, CollisionColor, thickness, 0f);
					}
				}
				else if (shape.Radius > 0f)
				{
					var centre = ToWorld(shape.Box.Center);
					var radius = Vector2.Distance(centre, ToWorld(shape.Box.Center + new Vector2(shape.Radius, 0f)));
					Debug.DrawCircle(centre, radius, CollisionColor);
				}
				else
				{
					DrawLocalRect(shape.Box, CollisionColor);
				}
			}
		}

		#endregion
	}
}
