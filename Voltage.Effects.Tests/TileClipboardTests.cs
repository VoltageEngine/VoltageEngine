using ImGuiNET;
using Microsoft.Xna.Framework;
using NUnit.Framework;
using Voltage.Editor.Hotkeys;
using Voltage.Editor.Tools.Tilemap;
using Voltage.Editor.Undo.Core;
using Voltage.Serialization;
using FreeTile = Voltage.TilemapRenderer.FreeTile;

namespace Voltage.Effects.Tests;

/// <summary>The Select tool over grid cells and free tiles: marquee, move, clipboard, undo and hotkeys. Tiles are 16 px.</summary>
[TestFixture, NonParallelizable]
public class TileClipboardTests
{
    private static readonly byte Turned = TilemapRenderer.MakeOrientation(1, true, false);

    private TilemapRenderer _map;
    private TilePaintTool _tool;

    [SetUp]
    public void SetUp()
    {
        Physics.Reset();
        EditorChangeTracker.Clear();
        _map = NewMap("tiles");
        _tool = new TilePaintTool { Target = _map, Tool = TileTool.Select };
    }

    [TearDown]
    public void TearDown()
    {
        EditorChangeTracker.Clear();
        Physics.Reset();
    }

    private static TilemapRenderer NewMap(string name) =>
        new Entity(name).AddComponent(new TilemapRenderer { AutoBuildColliders = false });

    private FreeTile[] Free() => _map.FreeTiles.ToArray();

    [TestCase(9f, true, Description = "7 of 16 px is 43.75%")]
    [TestCase(10f, false, Description = "6 of 16 px is 37.5%")]
    public void Marquee_takes_a_cell_or_free_tile_once_it_covers_forty_percent(float left, bool selected)
    {
        _map.SetTile(0, 0, 1);
        _map.SetTile(1, 0, 2);
        _map.AddFreeTile(new FreeTile(0, 40, 3));

        _tool.SelectLocalRegion(new RectangleF(left, 0, 60, 60));

        Assert.That(_tool.SelectedCellCount, Is.EqualTo(selected ? 2 : 1), "cell 1 is always fully inside");
        Assert.That(_tool.SelectedFreeTileCount, Is.EqualTo(selected ? 1 : 0));
    }

    [Test]
    public void Marquee_works_in_negative_cells_takes_collision_only_cells_and_skips_empty_ones()
    {
        _map.SetTile(-1, -1, 1);
        _map.SetCollision(-2, -1, true);
        _map.SetTile(-4, -1, 5);

        _tool.SelectLocalRegion(new RectangleF(-32, -16, 23, 16));
        Assert.That(_tool.SelectedCellCount, Is.EqualTo(2), "cell -1 is 7/16 covered, cell -2 fully");

        _tool.SelectLocalRegion(new RectangleF(-32, -16, 22, 16));
        Assert.That(_tool.SelectedCellCount, Is.EqualTo(1), "cell -1 is now 6/16 covered");

        _tool.SelectLocalRegion(new RectangleF(100, 100, 50, 50));
        Assert.That(_tool.HasAnySelection, Is.False, "a box over nothing selects nothing");
    }

    [Test]
    public void A_huge_marquee_selects_the_same_tiles_as_a_small_one()
    {
        _map.SetTile(0, 0, 1);
        _map.SetTile(900, 900, 2);
        _map.SetCollision(-900, 3, true);

        _tool.SelectLocalRegion(new RectangleF(-20000, -20000, 40000, 40000));

        Assert.That(_tool.SelectedCellCount, Is.EqualTo(3));
    }

    [Test]
    public void Modifier_boxes_add_a_plain_box_replaces_and_a_click_takes_the_topmost_thing()
    {
        _map.SetTile(0, 0, 1);
        _map.SetTile(5, 0, 2);
        _map.AddFreeTile(new FreeTile(2, 2, 3));

        _tool.SelectLocalRegion(new RectangleF(80, 0, 16, 16));
        _tool.SelectLocalRegion(new RectangleF(0, 0, 20, 20), additive: true);
        Assert.That((_tool.SelectedCellCount, _tool.SelectedFreeTileCount), Is.EqualTo((2, 1)));

        _tool.SelectLocalRegion(new RectangleF(80, 0, 16, 16));
        Assert.That((_tool.SelectedCellCount, _tool.SelectedFreeTileCount), Is.EqualTo((1, 0)));

        _tool.SelectLocalRegion(new RectangleF(4, 4, 0, 0));
        Assert.That((_tool.SelectedCellCount, _tool.SelectedFreeTileCount), Is.EqualTo((0, 1)), "a free tile wins over the cell under it");

        _tool.SelectLocalRegion(new RectangleF(1, 1, 0, 0), additive: true);
        Assert.That((_tool.SelectedCellCount, _tool.SelectedFreeTileCount), Is.EqualTo((1, 1)));

        _tool.SelectLocalRegion(new RectangleF(200, 200, 0, 0));
        Assert.That(_tool.HasAnySelection, Is.False, "a click on empty space clears");
    }

    [Test]
    public void Moving_a_mixed_selection_keeps_its_layout_and_is_one_undo_step()
    {
        _map.SetCellStack(0, 0, new[] { 3, 8 });
        _map.SetOrientation(0, 0, Turned);
        _map.SetCollision(0, 0, true);
        _map.AddFreeTile(new FreeTile(5, 3, 7, solid: true));
        _map.AddFreeTile(new FreeTile(300, 0, 9));
        _tool.SelectLocalRegion(new RectangleF(0, 0, 32, 32));

        Assert.That(_tool.MoveSelection(new Point(2, -1)), Is.True);

        Assert.That(_map.GetCellStack(2, -1), Is.EqualTo(new[] { 3, 8 }));
        Assert.That(_map.GetOrientation(2, -1), Is.EqualTo(Turned));
        Assert.That(_map.GetCollision(2, -1), Is.True);
        Assert.That(_map.HasTile(0, 0), Is.False);
        Assert.That(Free(), Is.EqualTo(new[] { new FreeTile(37, -13, 7, solid: true), new FreeTile(300, 0, 9) }));
        Assert.That(EditorChangeTracker.UndoActions.Count, Is.EqualTo(1));

        EditorChangeTracker.Undo();
        Assert.That(_map.GetCellStack(0, 0), Is.EqualTo(new[] { 3, 8 }));
        Assert.That(_map.GetFreeTile(0), Is.EqualTo(new FreeTile(5, 3, 7, solid: true)));
        Assert.That((_tool.SelectedCellCount, _tool.SelectedFreeTileCount), Is.EqualTo((1, 1)), "undo brings the selection back");

        EditorChangeTracker.Redo();
        Assert.That(_map.GetFreeTile(0), Is.EqualTo(new FreeTile(37, -13, 7, solid: true)));
        Assert.That(_map.GetCollision(2, -1), Is.True);
    }

    [Test]
    public void A_blocked_move_leaves_cells_and_free_tiles_where_they_were()
    {
        _map.SetTile(0, 0, 1);
        _map.SetTile(1, 0, 2);
        _map.AddFreeTile(new FreeTile(0, 0, 7));
        _tool.SelectLocalRegion(new RectangleF(0, 0, 16, 16));

        Assert.That(_tool.MoveSelection(new Point(1, 0)), Is.False);
        Assert.That(_map.GetFreeTile(0), Is.EqualTo(new FreeTile(0, 0, 7)));
        Assert.That(EditorChangeTracker.CanUndo, Is.False);
        Assert.That(_tool.SelectionMessage, Does.Contain("blocked"));
    }

    [Test]
    public void Nudging_steps_one_cell_four_with_the_big_step_and_the_snap_for_free_tiles_alone()
    {
        _map.SetTile(0, 0, 1);
        _tool.SelectLocalRegion(new RectangleF(0, 0, 16, 16));
        Assert.That(_tool.NudgeSelection(1, 0), Is.True);
        Assert.That(_tool.NudgeSelection(0, -1, big: true), Is.True);
        Assert.That(_map.GetTile(1, -4), Is.EqualTo(1));
        Assert.That(EditorChangeTracker.UndoActions.Count, Is.EqualTo(2));

        _tool.ClearTileSelection();
        _map.AddFreeTile(new FreeTile(100, 100, 2));
        _tool.FreeSnap = 8;
        _tool.SelectLocalRegion(new RectangleF(100, 100, 16, 16));
        Assert.That(_tool.NudgeSelection(-1, 1), Is.True);
        Assert.That(_map.GetFreeTile(0), Is.EqualTo(new FreeTile(92, 108, 2)));
    }

    [Test]
    public void Copy_and_paste_round_trip_stacks_orientation_collision_and_free_tile_offsets()
    {
        _map.SetCellStack(-2, 1, new[] { 3, 8, 4 });
        _map.SetOrientation(-2, 1, Turned);
        _map.SetCollision(-2, 1, true);
        _map.SetCollision(-1, 1, true);
        _map.AddFreeTile(new FreeTile(-29, 21, 7, Turned, solid: true));
        _tool.SelectLocalRegion(new RectangleF(-32, 16, 32, 16));
        Assert.That((_tool.SelectedCellCount, _tool.SelectedFreeTileCount), Is.EqualTo((2, 1)));

        Assert.That(_tool.CopySelection(), Is.True);
        Assert.That(EditorChangeTracker.CanUndo, Is.False, "copying edits nothing");
        Assert.That(_tool.PasteAt(new Point(10, 20)), Is.True);

        Assert.That(_map.GetCellStack(10, 20), Is.EqualTo(new[] { 3, 8, 4 }));
        Assert.That(_map.GetOrientation(10, 20), Is.EqualTo(Turned));
        Assert.That(_map.GetCollision(10, 20), Is.True);
        Assert.That(_map.HasTile(11, 20), Is.False);
        Assert.That(_map.GetCollision(11, 20), Is.True, "a collision-only cell is copied too");
        Assert.That(_map.GetFreeTile(1), Is.EqualTo(new FreeTile(163, 325, 7, Turned, solid: true)), "3 px right and 5 px down of the origin cell, as copied");
        Assert.That(_map.GetCellStack(-2, 1), Is.EqualTo(new[] { 3, 8, 4 }), "the source stays");
        Assert.That((_tool.SelectedCellCount, _tool.SelectedFreeTileCount), Is.EqualTo((2, 1)), "the pasted tiles are selected");
        Assert.That(EditorChangeTracker.UndoActions.Count, Is.EqualTo(1));

        EditorChangeTracker.Undo();
        Assert.That(_map.HasTile(10, 20), Is.False);
        Assert.That(_map.GetCollision(11, 20), Is.False);
        Assert.That(_map.FreeTileCount, Is.EqualTo(1));
        Assert.That(_tool.HasAnySelection, Is.False);

        EditorChangeTracker.Redo();
        Assert.That(_map.GetCellStack(10, 20), Is.EqualTo(new[] { 3, 8, 4 }));
        Assert.That(_map.FreeTileCount, Is.EqualTo(2));
        Assert.That(_tool.MoveSelection(new Point(0, 1)), Is.True, "redo reselects the pasted tiles");
        Assert.That(_map.GetFreeTile(1).Y, Is.EqualTo(341));
    }

    [Test]
    public void Paste_replaces_the_cells_it_covers_and_leaves_the_rest_and_undo_restores_them()
    {
        _map.SetTile(0, 0, 1);
        _map.SetTile(2, 0, 2);
        _map.SetCellStack(10, 0, new[] { 5, 6 });
        _map.SetCollision(10, 0, true);
        _map.SetTile(11, 0, 9);
        _tool.SelectLocalRegion(new RectangleF(0, 0, 48, 16));
        _tool.CopySelection();

        _tool.PasteAt(new Point(10, 0));
        Assert.That(_map.GetCellStack(10, 0), Is.EqualTo(new[] { 1 }));
        Assert.That(_map.GetCollision(10, 0), Is.False);
        Assert.That(_map.GetTile(11, 0), Is.EqualTo(9), "the hole in the copied block touches nothing");
        Assert.That(_map.GetTile(12, 0), Is.EqualTo(2));

        EditorChangeTracker.Undo();
        Assert.That(_map.GetCellStack(10, 0), Is.EqualTo(new[] { 5, 6 }));
        Assert.That(_map.GetCollision(10, 0), Is.True);
        Assert.That(_map.HasTile(12, 0), Is.False);
    }

    [Test]
    public void Free_tiles_alone_paste_at_a_pixel_and_keep_their_spacing()
    {
        _map.AddFreeTile(new FreeTile(7, 9, 1));
        _map.AddFreeTile(new FreeTile(20, 4, 2, solid: true));
        _tool.SelectLocalRegion(new RectangleF(0, 0, 40, 40));
        _tool.CopySelection();

        _tool.PasteAt(new Point(-100, 50));

        Assert.That(Free()[2..], Is.EqualTo(new[] { new FreeTile(-100, 55, 1), new FreeTile(-87, 50, 2, solid: true) }));
        Assert.That(_tool.SelectedFreeTileCount, Is.EqualTo(2));
    }

    [Test]
    public void Cut_removes_the_selection_as_one_step_and_pastes_back_identically()
    {
        _map.SetCellStack(0, 0, new[] { 3, 8 });
        _map.SetCollision(0, 0, true);
        _map.AddFreeTile(new FreeTile(4, 4, 7));
        _tool.SelectLocalRegion(new RectangleF(0, 0, 20, 20));

        Assert.That(_tool.CutSelection(), Is.True);
        Assert.That(_map.HasTile(0, 0), Is.False);
        Assert.That(_map.GetCollision(0, 0), Is.False);
        Assert.That(_map.FreeTileCount, Is.Zero);
        Assert.That(_tool.HasAnySelection, Is.False);
        Assert.That(EditorChangeTracker.UndoActions.Count, Is.EqualTo(1));

        Assert.That(_tool.PasteAt(Point.Zero), Is.True);
        Assert.That(_map.GetCellStack(0, 0), Is.EqualTo(new[] { 3, 8 }));
        Assert.That(_map.GetCollision(0, 0), Is.True);
        Assert.That(Free(), Is.EqualTo(new[] { new FreeTile(4, 4, 7) }));

        EditorChangeTracker.Undo();
        EditorChangeTracker.Undo();
        Assert.That(_map.GetCellStack(0, 0), Is.EqualTo(new[] { 3, 8 }), "undoing the cut brings the tiles back");
        Assert.That((_tool.SelectedCellCount, _tool.SelectedFreeTileCount), Is.EqualTo((1, 1)));
    }

    [Test]
    public void Duplicate_places_a_copy_on_click_and_leaves_the_clipboard_alone()
    {
        _map.SetTile(0, 0, 1);
        _map.AddFreeTile(new FreeTile(2, 2, 7));
        _tool.SelectLocalRegion(new RectangleF(0, 0, 18, 18));

        Assert.That(_tool.DuplicateSelection(), Is.True);
        Assert.That(_tool.IsPlacing, Is.True);
        Assert.That(_tool.CanPaste, Is.False);
        Assert.That(EditorChangeTracker.CanUndo, Is.False, "nothing changes until the click");

        Assert.That(_tool.PlaceFloatingAt(new Point(4, 4)), Is.True);
        Assert.That(_tool.IsPlacing, Is.False);
        Assert.That(_map.GetTile(4, 4), Is.EqualTo(1));
        Assert.That(_map.GetTile(0, 0), Is.EqualTo(1));
        Assert.That(_map.GetFreeTile(1), Is.EqualTo(new FreeTile(66, 66, 7)));
        Assert.That(EditorChangeTracker.UndoActions.Count, Is.EqualTo(1));
    }

    [Test]
    public void Placing_is_cancelled_by_deselecting_or_changing_tool_and_the_clipboard_survives_a_layer_change()
    {
        _map.SetTile(0, 0, 1);
        _tool.SelectLocalRegion(new RectangleF(0, 0, 16, 16));
        _tool.CopySelection();

        Assert.That(_tool.BeginPaste(), Is.True);
        _tool.Reset();
        Assert.That(_tool.IsPlacing, Is.False, "Escape cancels");

        _tool.BeginPaste();
        _tool.Tool = TileTool.Brush;
        Assert.That(_tool.IsPlacing, Is.False);
        Assert.That(_map.TileCount, Is.EqualTo(1));
        Assert.That(EditorChangeTracker.CanUndo, Is.False);

        var other = NewMap("other");
        _tool.Target = other;
        Assert.That(_tool.CanPaste, Is.True);
        Assert.That(_tool.BeginPaste(), Is.True);
        Assert.That(_tool.Tool, Is.EqualTo(TileTool.Select), "pasting switches to Select");
        Assert.That(_tool.PlaceFloatingAt(new Point(3, 3)), Is.True);
        Assert.That(other.GetTile(3, 3), Is.EqualTo(1), "same tileset and tile size, so another layer accepts it");
        Assert.That(_map.TileCount, Is.EqualTo(1));
    }

    [Test]
    public void Paste_into_a_layer_with_another_tileset_or_tile_size_is_blocked_with_a_message()
    {
        _map.SetTile(0, 0, 1);
        _tool.SelectLocalRegion(new RectangleF(0, 0, 16, 16));
        _tool.CopySelection();

        var otherTileset = NewMap("other tileset");
        otherTileset.Tileset = new AssetReference { AssetGuid = Guid.NewGuid() };
        _tool.Target = otherTileset;
        Assert.That(_tool.BeginPaste(), Is.False);
        Assert.That(_tool.PasteAt(Point.Zero), Is.False);
        Assert.That(_tool.SelectionMessage, Does.Contain("different tileset"));
        Assert.That(otherTileset.TileCount, Is.Zero);

        var bigTiles = NewMap("big tiles");
        bigTiles.Data = new TilemapRenderer.TilemapRendererComponentData
            { FallbackTileWidth = 32, FallbackTileHeight = 32, AutoBuildColliders = false };
        _tool.Target = bigTiles;
        Assert.That(_tool.PasteAt(Point.Zero), Is.False);
        Assert.That(_tool.SelectionMessage, Does.Contain("16x16").And.Contain("32x32"));
        Assert.That(EditorChangeTracker.CanUndo, Is.False);

        _tool.Target = null;
        Assert.That(_tool.BeginPaste(), Is.False);
        Assert.That(_tool.SelectionMessage, Does.Contain("layer"));
    }

    [Test]
    public void Deleting_a_mixed_selection_is_one_step_and_undo_restores_tiles_and_selection()
    {
        _map.SetTile(0, 0, 1);
        _map.AddFreeTile(new FreeTile(0, 0, 7));
        _map.AddFreeTile(new FreeTile(200, 0, 8));
        _tool.SelectLocalRegion(new RectangleF(0, 0, 16, 16));

        _tool.DeleteSelection();
        Assert.That(_map.TileCount, Is.Zero);
        Assert.That(Free(), Is.EqualTo(new[] { new FreeTile(200, 0, 8) }));
        Assert.That(EditorChangeTracker.UndoActions.Count, Is.EqualTo(1));

        EditorChangeTracker.Undo();
        Assert.That(_map.GetTile(0, 0), Is.EqualTo(1));
        Assert.That(_map.GetFreeTile(0), Is.EqualTo(new FreeTile(0, 0, 7)));
        Assert.That((_tool.SelectedCellCount, _tool.SelectedFreeTileCount), Is.EqualTo((1, 1)));
    }

    [Test]
    public void Four_quarter_turns_bring_a_mixed_selection_back()
    {
        _map.SetTile(0, 0, 1);
        _map.SetTile(2, 0, 2);
        _map.AddFreeTile(new FreeTile(21, 5, 7));
        _tool.SelectLocalRegion(new RectangleF(0, 0, 48, 16));
        var start = Free();

        _tool.RotateSelection(1);
        Assert.That(_map.GetTile(1, -1), Is.EqualTo(1));
        Assert.That(_map.GetTile(1, 1), Is.EqualTo(2));
        Assert.That(_map.GetFreeTile(0), Is.EqualTo(new FreeTile(11, 5, 7, TilemapRenderer.MakeOrientation(1, false, false))),
            "the free tile turns about the block's centre with the cells");
        Assert.That(EditorChangeTracker.UndoActions.Count, Is.EqualTo(1));

        for (var i = 0; i < 3; i++)
            _tool.RotateSelection(1);

        Assert.That(_map.GetTile(0, 0), Is.EqualTo(1));
        Assert.That(_map.GetTile(2, 0), Is.EqualTo(2));
        Assert.That(Free(), Is.EqualTo(start));
    }

    [Test]
    public void Ten_thousand_tiles_select_copy_and_paste_in_one_step()
    {
        for (var y = 0; y < 100; y++)
        for (var x = 0; x < 100; x++)
            _map.SetTile(x, y, (x + y) % 7);

        _tool.SelectLocalRegion(new RectangleF(0, 0, 1600, 1600));
        Assert.That(_tool.SelectedCellCount, Is.EqualTo(10000));

        _tool.CopySelection();
        Assert.That(_tool.PasteAt(new Point(200, 0)), Is.True);
        Assert.That(_map.TileCount, Is.EqualTo(20000));
        Assert.That(_map.GetTile(299, 99), Is.EqualTo((99 + 99) % 7));
        Assert.That(EditorChangeTracker.UndoActions.Count, Is.EqualTo(1));
    }

    [Test]
    public void Clipboard_hotkeys_are_the_platform_standard_rebindable_and_scoped_to_the_tile_tool()
    {
        foreach (var (id, key) in new[]
                 {
                     (EditorHotkeys.TileCopy, ImGuiKey.C), (EditorHotkeys.TileCut, ImGuiKey.X),
                     (EditorHotkeys.TilePaste, ImGuiKey.V), (EditorHotkeys.TileDuplicate, ImGuiKey.D),
                 })
        {
            var action = EditorHotkeys.Find(id);
            Assert.That(action, Is.Not.Null);
            Assert.That(action.Category, Is.EqualTo(EditorHotkeys.CategoryTilePalette));
            Assert.That(action.DefaultPrimary, Is.EqualTo(new HotkeyBinding(key, ctrl: true)));
            Assert.That(EditorHotkeys.FindConflict(action, action.DefaultPrimary), Is.Null,
                "the Scene Graph and Asset Browser use the same keys in their own windows");
        }

        // Tile cursor off, play mode, typing, or another window focused: the keys belong to someone else.
        Assert.That(TilePaintTool.ClipboardKeysActive(true, true, true, false, false), Is.True);
        Assert.That(TilePaintTool.ClipboardKeysActive(true, true, false, true, false), Is.True);
        Assert.That(TilePaintTool.ClipboardKeysActive(true, true, false, false, false), Is.False, "Scene Graph or Asset Browser focused");
        Assert.That(TilePaintTool.ClipboardKeysActive(true, false, true, true, false), Is.False);
        Assert.That(TilePaintTool.ClipboardKeysActive(false, true, true, true, false), Is.False);
        Assert.That(TilePaintTool.ClipboardKeysActive(true, true, true, true, true), Is.False);
    }

    [Test]
    public void Ctrl_stands_for_Cmd_when_a_binding_is_parsed_and_shown()
    {
        Assert.That(HotkeyBinding.TryParse("Cmd+C", out var cmd), Is.True);
        Assert.That(HotkeyBinding.TryParse("Ctrl+C", out var ctrl), Is.True);
        Assert.That(cmd, Is.EqualTo(ctrl));
        Assert.That(cmd, Is.EqualTo(new HotkeyBinding(ImGuiKey.C, ctrl: true)));
        Assert.That(cmd.ToString(), Is.EqualTo("Ctrl+C"), "one stored form on every platform");

#if OS_MAC
        Assert.That(cmd.ToDisplayString(), Is.EqualTo("Cmd+C"));
#else
        Assert.That(cmd.ToDisplayString(), Is.EqualTo("Ctrl+C"));
#endif
    }
}
