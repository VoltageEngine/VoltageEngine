---
title: Selecting and Moving Scene Tiles
sidebar_position: 12
---

# Selecting and Moving Scene Tiles

**Select** in the [Tile Palette](tile-palette.md) selects tiles already placed on a layer, in Edit mode, and moves, rotates, copies, cuts, pastes, duplicates and deletes them. It works on one layer at a time and takes grid cells and [free tiles](tile-palette.md#free-placement) together. Picking in the palette's source atlas only builds a brush stamp, and the ordinary transform tools move the whole layer entity.

Outside tile mode, double-clicking a layer's artwork selects the layer entity for inspection. The view stays where you clicked instead of jumping to the layer's origin.

![The Select tool with two separated cells selected and an empty cell between them](../images/editor-studio-graphite.png)

*Two separated cells selected on one layer. A move keeps the empty cell between them. The palette reports two selected cells.*

## Select

1. Choose **Select**. This turns on the tile cursor in the game view.
2. Drag from an empty spot to draw a selection box. The box follows the mouse in any direction, like the editor's entity box select, and is not tied to the grid.
3. Releasing selects every occupied cell and every free tile the box covers by at least 40% of its area, the same share the entity box select uses. Occupied means a cell with tiles or collision; empty cells are never selected.
4. To start a box on top of artwork, or to add to the selection, hold Ctrl/Cmd or Shift while dragging. Both keys add; neither removes.

A click without dragging takes the topmost thing under the cursor: a free tile first, otherwise the cell. Clicking empty space, or drawing a box over nothing, clears the selection. Selected cells and free tiles are outlined in cyan; past 512 of either, one outline around them all is drawn instead.

## Move

Drag anything selected to move the whole selection. Pressing on an occupied cell or a free tile that is not selected selects just that and moves it straight away. The destination is outlined in green while you drag.

- With cells in the selection, the move steps by whole cells, and selected free tiles travel the same distance, so a mixed selection keeps its layout.
- With only free tiles selected, the move steps by the palette's **Snap px**.
- With the game view focused, the arrow keys nudge the selection one cell, or one snap step for free tiles alone. Shift makes it four.

For a prop that spans several cells, such as a chair, box-select all of it first, then drag. Empty cells inside a box stay empty and never erase what is at the destination.

## Which layer

With **Pick layer in scene** on (the default), clicking an occupied cell switches to the frontmost visible layer that has a tile there. Hidden and disabled layers are skipped, and only occupied cells count, not a sparse layer's whole bounding box. Additive boxes stay on the current layer.

To work on a layer that sits behind other artwork, turn **Pick layer in scene** off and choose the **Layer** in the palette.

## Overlap rules

A cell's whole tile stack, its orientation and its collision move together; a single tile within a stack cannot be selected on its own. A move may overlap the selection's own starting cells. If any destination cell holds other tiles or collision on the same layer, the whole move is refused, free tiles included, the palette says why, nothing changes and no undo step is added. Free tiles may overlap anything. Other layers are never touched.

When the layer's **Build colliders on start** is on, its colliders are rebuilt after every move, rotation or deletion.

## Copy, cut, paste and duplicate

| Action | Windows and Linux | macOS | Button |
|---|---|---|---|
| Copy | `Ctrl+C` | `Cmd+C` | **Copy** |
| Cut | `Ctrl+X` | `Cmd+X` | **Cut** |
| Paste | `Ctrl+V` | `Cmd+V` | **Paste** |
| Duplicate | `Ctrl+D` | `Cmd+D` | **Duplicate** |

The keys work while the tile cursor is on and the game view or the Tile Palette has focus, so they never run together with the Scene Graph's or the Asset Browser's copy and paste, which need their own window focused. They can be rebound in **File > Settings > Custom Hotkeys**, under Tile Palette.

- **Copy** takes each selected cell's tile stack, orientation and collision flag, and each selected free tile with its pixel offset. The tiles stay in an editor clipboard until the next copy or cut; it is separate from the system clipboard and survives changing layer or scene.
- **Cut** copies, then removes the selection as one undo step.
- **Paste** picks the copied tiles up: a faint preview follows the cursor, centred on it, and a click in the game view places it. The grid part lands on whole cells; free tiles alone follow **Snap px**. Escape cancels. Each press of the key pastes once.
- **Duplicate** picks up a copy of the selection in the same way, without touching the clipboard. Entity Duplicate drops its copy in place; for tiles that would hide the copy under the original or overwrite it, so the copy goes to the cursor instead.

Pasted cells replace what is in the cells they cover, tiles and collision alike; cells the copied block did not contain are left alone. Pasted free tiles go on top of the layer's free tiles. The pasted tiles become the selection, so they can be dragged or nudged straight away. Previews past 4096 tiles draw only the first 4096 and the outline.

Paste works on another layer when it uses the same tileset and tile size: choose the **Layer** in the palette, then paste. Otherwise it is refused and the palette says why, since tile numbers mean different artwork on another tileset.

## Rotate, delete, cancel and undo

- **Rot -** and **Rot +**, or Q and E with the palette focused, turn the selected block a quarter turn around its centre and rotate each tile with it. Selected free tiles turn about the same centre; free tiles alone turn about the centre of their bounds. The same destination check applies to cells.
- **Delete**, or the Delete or Backspace key, clears the selected cells and their collision and removes the selected free tiles. Text fields keep their usual keys.
- **Deselect** clears the selection. Choosing another layer or loading another scene clears it too.
- **Escape** cancels a drag or a paste and clears the selection without changing anything. Leaving the game view cancels an unfinished box or drag, so a release outside it never applies a stale move. A paste waiting for its click stays up while the cursor is over other windows.
- Each move, nudge, rotation, paste, cut, duplicate or deletion is one scene undo step (Ctrl/Cmd+Z and Ctrl/Cmd+Y by default), covering tiles, stacks, orientation, collision and free tiles together. Undoing or redoing a move or rotation also restores the selection, as long as the same layer is active; redoing a paste selects the pasted tiles again.

A selection never creates colliders. Save the scene to keep the changes.

## Free tiles

The Select tool does not depend on the palette's **Free placement** button: free tiles are selected, moved, copied and deleted with the cells around them whichever way it is set. Removing free tiles in any other way, including undoing a placement, clears the free part of the selection.
