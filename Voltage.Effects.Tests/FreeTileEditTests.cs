using Microsoft.Xna.Framework;
using NUnit.Framework;
using Voltage.Editor.Hotkeys;
using Voltage.Editor.Tools.Tilemap;
using Voltage.Editor.Undo.ComponentActions;
using Voltage.Editor.Undo.Core;
using FreeTile = Voltage.TilemapRenderer.FreeTile;
using Op = Voltage.Editor.Undo.ComponentActions.FreeTileUndoAction.Op;

namespace Voltage.Effects.Tests;

[TestFixture, NonParallelizable]
public class FreeTileEditTests
{
    private TilemapRenderer _map;
    private TilePaintTool _tool;

    [SetUp]
    public void SetUp()
    {
        Physics.Reset();
        EditorChangeTracker.Clear();
        _map = new Entity("tiles").AddComponent(new TilemapRenderer { AutoBuildColliders = true });
        _tool = new TilePaintTool { Target = _map, Tool = TileTool.Select, FreePlacement = true };
    }

    [TearDown]
    public void TearDown()
    {
        EditorChangeTracker.Clear();
        Physics.Reset();
    }

    private FreeTile[] Snapshot() => _map.FreeTiles.ToArray();

    [Test]
    public void Stroke_ops_undo_and_redo_in_order_even_when_inserts_and_removes_interleave()
    {
        _map.AddFreeTile(new FreeTile(0, 0, 1));
        _map.AddFreeTile(new FreeTile(10, 0, 2));
        var before = Snapshot();

        var ops = new List<Op>();
        var added = new FreeTile(20, 0, 3);
        ops.Add(Op.Insert(_map.AddFreeTile(added), added));
        ops.Add(Op.Remove(0, _map.GetFreeTile(0)));
        _map.RemoveFreeTileAt(0);
        var replaced = _map.GetFreeTile(1).WithPosition(25, 5);
        ops.Add(Op.Replace(1, _map.GetFreeTile(1), replaced));
        _map.SetFreeTile(1, replaced);
        var inserted = new FreeTile(-5, -5, 4);
        _map.InsertFreeTile(0, inserted);
        ops.Add(Op.Insert(0, inserted));
        var after = Snapshot();

        EditorChangeTracker.PushUndo(new FreeTileUndoAction(_map, ops, "stroke"), _map.Entity, "stroke");
        EditorChangeTracker.Undo();
        Assert.That(Snapshot(), Is.EqualTo(before));
        EditorChangeTracker.Redo();
        Assert.That(Snapshot(), Is.EqualTo(after));
    }

    [Test]
    public void Moving_a_selection_keeps_draw_order_and_undo_restores_tiles_and_selection()
    {
        _map.AddFreeTile(new FreeTile(0, 0, 1));
        _map.AddFreeTile(new FreeTile(3, 2, 2, solid: true));
        _map.AddFreeTile(new FreeTile(200, 0, 3));
        _tool.SelectFreeRegion(new RectangleF(-1, -1, 30, 30));
        Assert.That(_tool.SelectedFreeTileCount, Is.EqualTo(2));

        Assert.That(_tool.MoveFreeSelection(new Point(7, -4)), Is.True);
        Assert.That(Snapshot(), Is.EqualTo(new[] { new FreeTile(7, -4, 1), new FreeTile(10, -2, 2, solid: true), new FreeTile(200, 0, 3) }));
        Assert.That(Physics.GetAllColliders().Single().Bounds, Is.EqualTo(new RectangleF(10, -2, 16, 16)), "moving a solid tile rebuilds colliders");

        EditorChangeTracker.Undo();
        Assert.That(_map.GetFreeTile(1), Is.EqualTo(new FreeTile(3, 2, 2, solid: true)));
        Assert.That(Physics.GetAllColliders().Single().Bounds, Is.EqualTo(new RectangleF(3, 2, 16, 16)));
        Assert.That(_tool.SelectedFreeTileCount, Is.EqualTo(2));
        EditorChangeTracker.Redo();
        Assert.That(_map.GetFreeTile(0), Is.EqualTo(new FreeTile(7, -4, 1)));
    }

    [Test]
    public void Four_quarter_turns_bring_tiles_and_orientation_back()
    {
        _map.AddFreeTile(new FreeTile(0, 0, 1, TilemapRenderer.MakeOrientation(0, true, false)));
        _map.AddFreeTile(new FreeTile(16, 0, 2));
        _map.AddFreeTile(new FreeTile(16, 16, 3));
        var start = Snapshot();
        _tool.SelectFreeRegion(new RectangleF(0, 0, 32, 32));

        _tool.RotateFreeSelection(1);
        Assert.That(_map.GetFreeTile(0), Is.EqualTo(new FreeTile(16, 0, 1, TilemapRenderer.MakeOrientation(1, true, false))));
        Assert.That(_map.GetFreeTile(2), Is.EqualTo(new FreeTile(0, 16, 3, TilemapRenderer.MakeOrientation(1, false, false))));

        for (var i = 0; i < 3; i++)
            _tool.RotateFreeSelection(1);
        Assert.That(Snapshot(), Is.EqualTo(start));
        Assert.That(EditorChangeTracker.UndoActions.Count, Is.EqualTo(4));
    }

    [Test]
    public void A_turn_and_its_opposite_cancel_exactly_around_a_half_pixel_centre()
    {
        _map.AddFreeTile(new FreeTile(0, 0, 1));
        _map.AddFreeTile(new FreeTile(17, 0, 2));
        var start = Snapshot();
        _tool.SelectFreeRegion(new RectangleF(0, 0, 40, 16));

        _tool.RotateFreeSelection(1);
        _tool.RotateFreeSelection(-1);
        Assert.That(Snapshot(), Is.EqualTo(start));
    }

    [Test]
    public void Deleting_restores_tiles_at_their_indices_and_the_selection_on_undo()
    {
        for (var i = 0; i < 5; i++)
            _map.AddFreeTile(new FreeTile(i * 40, 0, i, solid: i % 2 == 0));
        var start = Snapshot();
        _tool.SelectFreeRegion(new RectangleF(30, 0, 100, 4));
        Assert.That(_tool.SelectedFreeTileCount, Is.EqualTo(3));

        _tool.DeleteFreeSelection();
        Assert.That(Snapshot(), Is.EqualTo(new[] { start[0], start[4] }));
        Assert.That(_tool.HasFreeSelection, Is.False);
        Assert.That(Physics.GetAllColliders().Count(), Is.EqualTo(2));

        EditorChangeTracker.Undo();
        Assert.That(Snapshot(), Is.EqualTo(start));
        Assert.That(_tool.SelectedFreeTileCount, Is.EqualTo(3));
        Assert.That(Physics.GetAllColliders().Count(), Is.EqualTo(3));
        EditorChangeTracker.Redo();
        Assert.That(_map.FreeTileCount, Is.EqualTo(2));
        Assert.That(_tool.HasFreeSelection, Is.False);
    }

    [Test]
    public void Selection_is_dropped_when_indices_shift_outside_the_tool()
    {
        _map.AddFreeTile(new FreeTile(0, 0, 1));
        _map.AddFreeTile(new FreeTile(50, 0, 2));
        _tool.SelectFreeRegion(new RectangleF(49, 0, 2, 2));
        Assert.That(_tool.HasFreeSelection, Is.True);
        _map.AddFreeTile(new FreeTile(90, 0, 3));
        Assert.That(_tool.HasFreeSelection, Is.True, "an append keeps indices valid");
        _map.RemoveFreeTileAt(0);
        Assert.That(_tool.HasFreeSelection, Is.False);
        Assert.That(_tool.MoveFreeSelection(new Point(1, 0)), Is.False);
    }

    [Test]
    public void A_click_sized_box_selects_only_the_topmost_tile()
    {
        _map.AddFreeTile(new FreeTile(0, 0, 1));
        _map.AddFreeTile(new FreeTile(4, 4, 2));
        _tool.SelectFreeRegion(new RectangleF(6, 6, 0, 0));
        Assert.That(_tool.SelectedFreeTileCount, Is.EqualTo(1));
        _tool.RotateFreeSelection(2);
        Assert.That(_map.GetFreeTile(0).Orientation, Is.Zero);
        Assert.That(_map.GetFreeTile(1).Orientation, Is.EqualTo(2));
    }

    [Test]
    public void Collision_changes_rebuild_colliders_on_undo_and_redo()
    {
        _map.AutoBuildColliders = false;
        _map.AddFreeTile(new FreeTile(0, 0, 1));
        var ops = new List<Op> { Op.Replace(0, _map.GetFreeTile(0), _map.GetFreeTile(0).WithSolid(true)) };
        _map.SetFreeTile(0, _map.GetFreeTile(0).WithSolid(true));
        FreeTileUndoAction.Finish(_map, ops);
        EditorChangeTracker.PushUndo(new FreeTileUndoAction(_map, ops, "solid"), _map.Entity, "solid");
        Assert.That(Physics.GetAllColliders().Count(), Is.EqualTo(1));

        EditorChangeTracker.Undo();
        Assert.That(Physics.GetAllColliders(), Is.Empty);
        EditorChangeTracker.Redo();
        Assert.That(Physics.GetAllColliders().Count(), Is.EqualTo(1));
    }

    [Test]
    public void Mode_settings_clamp_and_hotkeys_are_registered_without_conflicts()
    {
        _tool.FreeSnap = 0;
        Assert.That(_tool.FreeSnap, Is.EqualTo(1));
        _tool.FreeSnap = 100000;
        Assert.That(_tool.FreeSnap, Is.EqualTo(TilePaintTool.MaxFreeSnap));

        foreach (var (id, key) in new[] { (EditorHotkeys.TileFreePlacement, ImGuiNET.ImGuiKey.F), (EditorHotkeys.TileStackWhileDragging, ImGuiNET.ImGuiKey.G) })
        {
            var action = EditorHotkeys.Find(id);
            Assert.That(action, Is.Not.Null);
            Assert.That(action.Category, Is.EqualTo(EditorHotkeys.CategoryTilePalette));
            Assert.That(action.Primary.Key, Is.EqualTo(key));
            Assert.That(EditorHotkeys.FindConflict(action, action.Primary), Is.Null);
        }

        _tool.FreePlacement = false;
        Assert.That(_tool.HasFreeSelection, Is.False);
    }
}
