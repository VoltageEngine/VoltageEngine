---
title: Tile Palette
sidebar_position: 11
---

# Tile Palette

Open **View > Window > Tile Palette**. The palette ties together a [tileset](tilesets.md), the scene layer you paint on and the tile tool used in the game view. Picking tiles in its source atlas builds a brush stamp; **Scene Select** works on tiles already placed in the scene.

![Tile Palette with an active layer, wrapped tool buttons and Scene Select controls](../images/tile-palette.png)

*The active layer and scene tool are separate from the source atlas below. Tool and action buttons wrap when the window is narrow.*

Painting needs the tile cursor, which works in Edit mode. Choosing a tool turns it on; otherwise press **Activate (B)** or the B (or 5) hotkey. The banner at the top says whether it is active.

## Paint a layer

1. Choose a **Layer**, or type in **Search layers** to find one by name. To make a new one, press **New Layer**, which creates an entity with a `TilemapRenderer` for the current tileset. Dropping a `.vtileset` from the Asset Browser into the game view also creates a layer.
2. Under **Tileset**, assign the tileset. **New Tileset** and **Edit Tileset** open the [Tileset Editor](tilesets.md), and **Sync Changes** rereads edited source art.
3. Pick tiles in the source atlas: click one, or drag a rectangle. Ctrl/Cmd adds another box, Ctrl/Cmd-clicking a picked cell removes its box, and Shift grows the last box. Gaps between boxes stay holes in the stamp. **Clear** drops the pick. Middle-drag pans the atlas and Ctrl+wheel zooms it.
4. Choose **Brush** and click or drag in the game view.
5. Save the scene to keep the painted cells. Tileset changes are saved separately, in the Tileset Editor.

With an empty scene, assign a tileset and start painting: the first stroke creates a layer for it.

| Tool | Use |
|---|---|
| Brush | Stamp the picked tiles. Shift or right-drag erases. |
| Eraser | Clear cells under the stamp's footprint. |
| Rect | Drag a rectangle; the stamp repeats across it. Shift or right-drag erases. Grid only. |
| Fill | Flood-fill the connected area matching the clicked tile, within the painted area plus a margin. Grid only. |
| Pick | Copy a placed tile into the brush and switch back to Brush. |
| Scene Select | Select and move placed cells; see [Selecting and Moving Scene Tiles](tile-selection.md). |

A click always places the stamp at the hovered cell. With **Stack while dragging** off (the default), a drag steps by the stamp's own size, laying stamps edge to edge and replacing what is there. With it on, a drag follows the cursor cell by cell: tiles with transparency stack on top of existing tiles, while opaque tiles replace them. Fully transparent tiles in a stamp are always skipped. G toggles it, and the setting is kept between sessions.

**Rot -**, **Rot +**, **Flip X**, **Flip Y** and **Reset** under **Orient** set the brush orientation, and the preview shows the stamp as it will be painted. While the palette has focus, Q and E rotate and Z and X flip; with a Scene Select selection, Q and E rotate the selection instead. F and G work with the palette focused or while painting in the game view. These keys can be rebound in the hotkey settings under Tile Palette.

Turn on **Autotile** and choose a terrain to paint terrain instead of fixed tiles: each cell takes the edge or corner tile that fits its neighbours, using the terrain masks set in the Tileset Editor.

![Source atlas controls showing one tile selected for a one-cell brush stamp](../images/tile-palette-source.png)

*Picking in the source atlas makes a 1×1 brush stamp. It does not select or move tiles already painted in the scene.*

## Free placement

**Free placement** (F) places tiles off the grid, at the cursor in layer pixels, for props and details that should not line up with the cells. The tiles are still part of the layer: they use its tileset, material, lighting, animation and transform, and draw above its grid tiles, newest on top. They are saved with the scene. **Snap px** rounds positions to a multiple of that many pixels; 1, the default, is no snapping. Both settings are kept between sessions.

| Tool | With free placement on |
|---|---|
| Brush | Shows a faint preview of the stamp centred on the cursor, and places it on click. Multi-tile stamps keep their layout, and fully transparent tiles are skipped. A drag steps by the stamp's size, or with **Stack while dragging** on drops a stamp at every snap step, so raise the snap for a sparser trail. Shift or right-drag erases. |
| Eraser | Removes the topmost free tile under the cursor. During a drag it removes the next one only after the cursor leaves the tile it just removed, so it does not eat a whole pile at once. |
| Pick | Picks the topmost free tile under the cursor, or the grid tile when there is none. |
| Scene Select | Selects free tiles: click one, or drag a box over them (Ctrl/Cmd or Shift adds). Drag a selected tile to move the selection by the snap step. Q and E rotate it about its centre, and Delete removes it. |
| Rect, Fill | Unchanged: they paint grid cells. |

New free tiles have no collision. In Collision mode, Brush turns collision on for each free tile it passes over and Eraser (or Shift or right-drag) turns it off. The overlay draws the colliders they will get, from the tile's collision shape in the tileset (box, circle, slope or custom, one-way included), turned with the tile. Boxes that touch edge to edge merge into one collider. Every stroke, move, rotation and deletion is one undo step.

Free tiles need a Voltage build that knows them. A scene with free tiles is saved as scene format 2, so an older editor warns that it was written by a newer Voltage build when it opens it; it still loads the scene without them and drops them if it saves it. Scenes without free tiles stay at format 1 and save exactly as before. Prefab files carry no format version, so an older editor drops free tiles from a prefab without a warning.

## Collision mode

**Mode** switches between **Tiles** and **Collision**. Collision mode paints the active layer's collision mask instead of its art: Brush, Rect and Fill mark cells solid, and Shift or right-drag clears them. The panel shows how many solid cells there are and how many colliders they merge into.

| Control | Effect |
|---|---|
| Physics layer | The layer the generated colliders belong to |
| Collides with | The layers they collide with |
| Is trigger | Colliders report overlaps but do not block |
| Build colliders on start | Build the colliders when the scene starts, and after moves in Scene Select |
| Solid from all tiles | Mark every painted cell solid |
| Solid from flagged tiles | Mark only cells whose tile is flagged Solid in the tileset |
| Rebuild colliders | Regenerate the colliders from the mask now |
| Clear collision | Empty the mask |

Physics layers come from **Project > Settings > Physics Layers**. Scene Select works in either mode and moves tiles, orientation and collision together.

## Layers

The **Layer** selector decides where painting goes. Changing it clears any Scene Select selection, so a selection from one layer can never edit another.

**Layer order** lists every tilemap layer in the scene, front to back. Each row has its order number, name, a visibility toggle, a per-layer debug render toggle, its render layer and its depth. Click rows to pick them (Ctrl/Cmd toggles, Shift picks a range), then drag them to a new place, or right-click and use **Move to order**. Picked layers move as one block and each reorder is a single undo step. A lower render layer draws in front, the same as for sprites; layers sharing a render layer are ordered by depth, which reordering sets for you. **Debug Render** toggles collider outlines and gizmos for all tilemap layers at once.

## Grid

The grid follows the active layer's transform and tile size. The **Grid** eye shows or hides it, and **Always** keeps it visible when the tile cursor is off. **Grid color**, **Grid thickness** and **Cursor thickness** style the overlays; thicknesses are in screen pixels, so they stay constant as you zoom.

Related: [Tilesets](tilesets.md), [Selecting and Moving Scene Tiles](tile-selection.md), [Main Windows](windows.md), [Scenes and Prefabs](scenes-and-prefabs.md), [Tilemaps in code](../scripting/tilemaps.md).
