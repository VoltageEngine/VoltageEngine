using System.Reflection;
using Microsoft.Xna.Framework;
using NUnit.Framework;
using Voltage.Persistence;
using Voltage.Serialization;
using Voltage.Tilesets;
using FreeTile = Voltage.TilemapRenderer.FreeTile;
using TilemapData = Voltage.TilemapRenderer.TilemapRendererComponentData;

namespace Voltage.Effects.Tests;

[TestFixture, NonParallelizable]
public class FreeTileTests
{
    // The settings Scene.Serialization uses for engine component data.
    private static readonly JsonSettings SceneComponentSettings = new()
    {
        PrettyPrint = true,
        TypeNameHandling = TypeNameHandling.Auto,
        PreserveReferencesHandling = false
    };

    private readonly List<string> _warnings = new();

    [SetUp]
    public void SetUp()
    {
        Physics.Reset();
        ComponentDataSerializationBootstrap.EnsureInitialized();
        _warnings.Clear();
        Debug.OnLogEntry += CollectWarning;
    }

    [TearDown]
    public void TearDown()
    {
        Debug.OnLogEntry -= CollectWarning;
        Physics.Reset();
    }

    private void CollectWarning(Debug.LogEntry entry)
    {
        if (entry.Type == Debug.LogType.Warn && entry.Message.Contains("TilemapRenderer"))
            _warnings.Add(entry.Message);
    }

    private static TilemapRenderer NewMap(bool autoBuild = false) =>
        new Entity("tiles").AddComponent(new TilemapRenderer { AutoBuildColliders = autoBuild });

    private static TilemapRenderer Load(TilemapData data)
    {
        var map = NewMap();
        map.Data = data;
        return map;
    }

    private static string Encode(TilemapRenderer map) => Json.ToJson(map.Data, SceneComponentSettings);

    [Test]
    public void Only_scenes_with_free_tiles_are_written_as_the_newer_scene_format()
    {
        var map = NewMap();
        var entity = new Voltage.Data.SceneData.SceneEntityData { EntityData = new Voltage.Data.EntityData() };
        var scene = new Voltage.Data.SceneData { Entities = { entity } };
        entity.EntityData.ComponentDataList.Add(new ComponentDataEntry { Json = Encode(map) });

        Assert.That(scene.RequiredFormatVersion(), Is.EqualTo(Voltage.Data.SceneData.BaseFormatVersion));

        map.AddFreeTile(new FreeTile(3, 4, 1));
        entity.EntityData.ComponentDataList[0] = new ComponentDataEntry { Json = Encode(map) };

        Assert.That(scene.RequiredFormatVersion(), Is.EqualTo(Voltage.Data.SceneData.FreeTilesFormatVersion));
        Assert.That(new Voltage.Data.SceneData { FormatVersion = Voltage.Data.SceneData.FreeTilesFormatVersion }.IsFromNewerBuild, Is.False);
    }

    private static TilemapRenderer GridOnlyMap()
    {
        var map = NewMap();
        map.SetTile(0, 0, 3);
        map.SetTile(-40, 7, 12);
        map.SetCellStack(5, -2, new[] { 1, 9, 4 });
        map.SetOrientation(5, -2, TilemapRenderer.MakeOrientation(3, true, false));
        map.SetCollision(0, 0, true);
        map.SetCollision(70, 70, true);
        return map;
    }

    [Test]
    public void Grid_only_layer_writes_no_free_tile_key_and_resaves_unchanged_through_both_readers()
    {
        var json = Encode(GridOnlyMap());
        Assert.That(json, Does.Not.Contain("FreeTiles"), "an unused field must not change files that never use it");

        var viaAot = Load((TilemapData)AotDeserializers.DeserializeTilemapRenderer(json));
        var viaReflection = Load(Json.FromJson<TilemapData>(json));

        Assert.That(Encode(viaAot), Is.EqualTo(json));
        Assert.That(Encode(viaReflection), Is.EqualTo(json));
        Assert.That(viaAot.GetCellStack(5, -2), Is.EqualTo(new[] { 1, 9, 4 }));
        Assert.That(viaAot.GetOrientation(5, -2), Is.EqualTo(TilemapRenderer.MakeOrientation(3, true, false)));
        Assert.That(viaAot.GetCollision(70, 70), Is.True);
        Assert.That(viaAot.FreeTileCount, Is.Zero);
        Assert.That(_warnings, Is.Empty);
    }

    [Test]
    public void Legacy_tilemap_json_loads_with_no_free_tiles_and_no_warning()
    {
        var data = (TilemapData)AotDeserializers.DeserializeTilemapRenderer(
            """{"ChunkCoords":[0,-1],"ChunkData":["0*1017,318,319,0*5"],"AutoBuildColliders":false}""");
        var map = Load(data);

        Assert.That(map.TileCount, Is.EqualTo(2));
        Assert.That(map.FreeTileCount, Is.Zero);
        Assert.That(map.Data is TilemapData saved && saved.FreeTiles.Length == 0, Is.True);
        Assert.That(_warnings, Is.Empty);
    }

    [Test]
    public void Free_tiles_round_trip_through_reflection_and_aot_in_draw_order()
    {
        var source = GridOnlyMap();
        var tiles = new[]
        {
            new FreeTile(-37, 5, 3),
            new FreeTile(100000, -200000, 7, 0x0D, true),
            new FreeTile(-37, 5, 3, 1),
            new FreeTile(0, 0, 0, 0x0F, true),
        };
        foreach (var tile in tiles)
            source.AddFreeTile(tile);

        var json = Encode(source);
        Assert.That(json, Does.Contain("FreeTiles"));

        foreach (var loaded in new[]
                 {
                     Load((TilemapData)AotDeserializers.DeserializeTilemapRenderer(json)),
                     Load(Json.FromJson<TilemapData>(json)),
                 })
        {
            Assert.That(loaded.FreeTiles, Is.EqualTo(tiles));
            Assert.That(loaded.SolidFreeTileCount, Is.EqualTo(2));
            Assert.That(loaded.GetCellStack(5, -2), Is.EqualTo(new[] { 1, 9, 4 }));
            Assert.That(Encode(loaded), Is.EqualTo(json));
        }

        Assert.That(_warnings, Is.Empty, "the rebuild check must accept free tiles");
    }

    [Test]
    public void Malformed_free_tile_entries_are_skipped_with_one_warning()
    {
        var map = Load(new TilemapData
        {
            FreeTiles = new[] { "1,2,3", "x,1,2", "1,2,-1", "1,2,3,256", "1,2,3,4,1,9", "", "1,2", "5,-6,7,8,1", " 1,2,3", "2000000000,0,1", "0,-16777217,1" }
        });

        Assert.That(map.FreeTiles, Is.EqualTo(new[] { new FreeTile(1, 2, 3), new FreeTile(5, -6, 7, 8, true) }));
        Assert.That(_warnings, Has.Count.EqualTo(1).And.Some.Contains("Skipped 9 malformed"));
    }

    [Test]
    public void Picking_and_queries_follow_draw_order_through_random_edits()
    {
        var map = NewMap();
        var random = new System.Random(1234);
        var expected = new List<FreeTile>();

        for (var step = 0; step < 3000; step++)
        {
            var roll = random.Next(10);
            var tile = new FreeTile(random.Next(-2000, 2000), random.Next(-2000, 2000), random.Next(4),
                (byte)random.Next(16), random.Next(3) == 0);

            if (roll < 5 || expected.Count == 0)
            {
                map.AddFreeTile(tile);
                expected.Add(tile);
            }
            else if (roll < 6)
            {
                var at = random.Next(expected.Count + 1);
                map.InsertFreeTile(at, tile);
                expected.Insert(at, tile);
            }
            else if (roll < 8)
            {
                // Popping the top tile takes the bucket fast path; anything else marks the buckets for a rebuild.
                var at = roll == 6 ? expected.Count - 1 : random.Next(expected.Count);
                map.RemoveFreeTileAt(at);
                expected.RemoveAt(at);
            }
            else
            {
                var at = random.Next(expected.Count);
                var moved = expected[at].WithPosition(expected[at].X + random.Next(-600, 600), expected[at].Y + random.Next(-600, 600));
                map.SetFreeTile(at, moved);
                expected[at] = moved;
            }

            if (step % 7 != 0)
                continue;

            Assert.That(map.FreeTiles, Is.EqualTo(expected));
            Assert.That(map.SolidFreeTileCount, Is.EqualTo(expected.Count(t => t.Solid)));
            if (expected.Count > 0)
            {
                Assert.That(map.Bounds.Left, Is.EqualTo(expected.Min(t => t.X)).Within(0.01f));
                Assert.That(map.Bounds.Top, Is.EqualTo(expected.Min(t => t.Y)).Within(0.01f));
                Assert.That(map.Bounds.Right, Is.EqualTo(expected.Max(t => t.X) + 16).Within(0.01f));
                Assert.That(map.Bounds.Bottom, Is.EqualTo(expected.Max(t => t.Y) + 16).Within(0.01f));
            }

            for (var probe = 0; probe < 20; probe++)
            {
                var point = new Vector2(random.Next(-2100, 2100) + 0.5f, random.Next(-2100, 2100) + 0.5f);
                var topmost = expected.FindLastIndex(t => map.GetFreeTileRect(t).Contains(point));
                Assert.That(map.FindFreeTileAt(point), Is.EqualTo(topmost));

                var box = new RectangleF(point.X, point.Y, random.Next(1, 500), random.Next(1, 500));
                var found = new List<int>();
                map.FindFreeTiles(box, found);
                var brute = Enumerable.Range(0, expected.Count).Where(i => map.GetFreeTileRect(expected[i]).Intersects(box));
                Assert.That(found, Is.EqualTo(brute));
            }
        }
    }

    [Test]
    public void Revision_changes_only_when_indices_shift()
    {
        var map = NewMap();
        var start = map.FreeTileRevision;
        map.AddFreeTile(new FreeTile(0, 0, 1));
        map.SetFreeTile(0, new FreeTile(5, 5, 1));
        Assert.That(map.FreeTileRevision, Is.EqualTo(start));
        map.InsertFreeTile(0, new FreeTile(1, 1, 1));
        Assert.That(map.FreeTileRevision, Is.Not.EqualTo(start));
        var afterInsert = map.FreeTileRevision;
        map.RemoveFreeTileAt(1);
        Assert.That(map.FreeTileRevision, Is.Not.EqualTo(afterInsert));
    }

    [Test]
    public void Extreme_pick_points_return_without_looping()
    {
        var map = NewMap();
        map.AddFreeTile(new FreeTile(int.MaxValue - 4, int.MinValue, 1));
        Assert.That(map.FindFreeTileAt(new Vector2(float.PositiveInfinity, float.NegativeInfinity)), Is.EqualTo(-1));
        Assert.That(map.FindFreeTileAt(new Vector2(float.NaN, 3e38f)), Is.EqualTo(-1));
        var found = new List<int>();
        map.FindFreeTiles(new RectangleF(-3e38f, -3e38f, float.MaxValue, float.MaxValue), found);
        Assert.That(found, Is.EqualTo(new[] { 0 }));

        var hugeTiles = Load(new TilemapData { FallbackTileWidth = 2_000_000_000, FallbackTileHeight = 2_000_000_000, FreeTiles = new[] { "0,0,1" } });
        Assert.That(hugeTiles.FindFreeTileAt(new Vector2(5, 5)), Is.EqualTo(0), "a huge tile size must not make picking scan millions of buckets");
    }

    [Test]
    public void Free_tiles_grow_the_layer_bounds()
    {
        var map = NewMap();
        map.SetTile(0, 0, 1);
        map.AddFreeTile(new FreeTile(-50, 300, 1));
        var bounds = map.Bounds;
        Assert.That(bounds.Left, Is.EqualTo(-50f).Within(0.01f));
        Assert.That(bounds.Bottom, Is.EqualTo(316f).Within(0.01f));
        Assert.That(bounds.Right, Is.EqualTo(16f).Within(0.01f));
    }

    [Test]
    public void Solid_boxes_merge_edge_to_edge_and_only_solid_tiles_collide()
    {
        var map = NewMap();
        map.AddFreeTile(new FreeTile(0, 0, 1, solid: true));
        map.AddFreeTile(new FreeTile(16, 0, 1, solid: true));
        map.AddFreeTile(new FreeTile(32, 0, 1, solid: true));
        map.AddFreeTile(new FreeTile(0, 16, 1, solid: true));
        map.AddFreeTile(new FreeTile(100, 3, 1, solid: true));
        map.AddFreeTile(new FreeTile(200, 200, 1));
        map.RebuildColliders();

        var boxes = Physics.GetAllColliders().Select(c => c.Bounds).OrderBy(b => b.X).ThenBy(b => b.Y).ToList();
        Assert.That(boxes, Is.EqualTo(new[]
        {
            new RectangleF(0, 0, 48, 16),
            new RectangleF(0, 16, 16, 16),
            new RectangleF(100, 3, 16, 16),
        }));

        map.SetFreeTile(4, map.GetFreeTile(4).WithSolid(false));
        map.RebuildColliders();
        Assert.That(Physics.GetAllColliders().Count(), Is.EqualTo(2));
    }

    [Test]
    public void Grid_collision_is_unchanged_by_free_tiles()
    {
        var map = GridOnlyMap();
        map.RebuildColliders();
        var gridOnly = Physics.GetAllColliders().Select(c => c.Bounds).ToList();

        map.AddFreeTile(new FreeTile(16, 0, 1, solid: true));
        map.RebuildColliders();
        var all = Physics.GetAllColliders().Select(c => c.Bounds).ToList();

        Assert.That(all, Is.EquivalentTo(gridOnly.Append(new RectangleF(16, 0, 16, 16))),
            "grid colliders stay as they were and never merge with free ones");
    }

    [Test]
    public void Tileset_shapes_turn_with_the_free_tile()
    {
        var asset = new TilesetAsset { TileWidth = 16, TileHeight = 16 };
        asset.Tiles.Add(new TilesetTileInfo { Index = 1, CollisionShape = TileCollisionShape.SlopeUpRight });
        asset.Tiles.Add(new TilesetTileInfo { Index = 2, CollisionShape = TileCollisionShape.SlopeUpLeft });
        asset.Tiles.Add(new TilesetTileInfo { Index = 3, OneWay = true });
        asset.Tiles.Add(new TilesetTileInfo { Index = 4, CollisionShape = TileCollisionShape.Circle });
        asset.Tiles.Add(new TilesetTileInfo { Index = 5, CollisionShape = TileCollisionShape.None });
        asset.Tiles.Add(new TilesetTileInfo { Index = 6, CollisionShape = TileCollisionShape.Custom, CustomColliderName = "wedge" });
        asset.CustomColliders.Add(new TilesetCollider { Name = "wedge", Points = { new(0, 0), new(1, 0), new(0, 0.5f) } });
        asset.Tiles.Add(new TilesetTileInfo { Index = 7, CollisionShape = TileCollisionShape.Custom, CustomColliderName = "line" });
        asset.CustomColliders.Add(new TilesetCollider { Name = "line", Points = { new(0, 0), new(0.5f, 0.5f), new(1, 1) } });

        // Grid references: SlopeUpRight in cell (0, 0) and SlopeUpLeft in cell (2, 0).
        var grid = NewMap();
        UseTileset(grid, asset);
        grid.SetTile(0, 0, 1);
        grid.SetCollision(0, 0, true);
        grid.SetTile(2, 0, 2);
        grid.SetCollision(2, 0, true);
        grid.RebuildColliders();
        var gridColliders = Physics.GetAllColliders().ToList();
        var upRight = WorldPoints(gridColliders.Single(c => c.Bounds.X == 0));
        var upLeft = WorldPoints(gridColliders.Single(c => c.Bounds.X == 32));
        Physics.Reset();

        var map = NewMap();
        UseTileset(map, asset);
        map.AddFreeTile(new FreeTile(0, 0, 1, solid: true));
        map.AddFreeTile(new FreeTile(32, 0, 1, TilemapRenderer.MakeOrientation(0, true, false), true));
        map.AddFreeTile(new FreeTile(64, 0, 1, TilemapRenderer.MakeOrientation(1, false, false), true));
        map.AddFreeTile(new FreeTile(0, 40, 3, solid: true));
        map.AddFreeTile(new FreeTile(32, 40, 3, TilemapRenderer.MakeOrientation(2, false, false), true));
        map.AddFreeTile(new FreeTile(64, 40, 4, solid: true));
        map.AddFreeTile(new FreeTile(96, 40, 5, solid: true));
        map.AddFreeTile(new FreeTile(128, 40, 6, TilemapRenderer.MakeOrientation(0, false, true), true));
        map.AddFreeTile(new FreeTile(160, 40, 7, solid: true));
        map.RebuildColliders();
        var colliders = Physics.GetAllColliders().ToList();
        Assert.That(colliders, Has.Count.EqualTo(7), "the None tile and the collinear custom shape add nothing");

        var slope = colliders.Single(c => c.Bounds.X == 0 && c.Bounds.Y == 0);
        Assert.That(WorldPoints(slope), Is.EquivalentTo(upRight), "an unturned slope matches the grid slope");

        // Mirrored SlopeUpRight is the grid's SlopeUpLeft, still wound clockwise.
        var mirrored = colliders.Single(c => c.Bounds.X == 32 && c.Bounds.Y == 0);
        Assert.That(WorldPoints(mirrored), Is.EquivalentTo(upLeft));
        Assert.That(SignedArea(WorldPoints(mirrored)), Is.EqualTo(SignedArea(upLeft)).Within(0.01f));

        // A quarter turn maps (x, y) about the centre to (-y, x).
        var turned = colliders.Single(c => c.Bounds.X == 64 && c.Bounds.Y == 0);
        var expected = upRight.Select(p => new Vector2(-(p.Y - 8) + 8 + 64, p.X - 8 + 8)).ToArray();
        Assert.That(WorldPoints(turned), Is.EquivalentTo(expected));
        Assert.That(SignedArea(WorldPoints(turned)), Is.EqualTo(SignedArea(upRight)).Within(0.01f));

        Assert.That(colliders.Single(c => c.Bounds.X == 0 && c.Bounds.Y == 40).OneWayNormal, Is.EqualTo(new Vector2(0, -1)));
        var upsideDown = colliders.Single(c => c.Bounds.X == 32 && c.Bounds.Y == 40).OneWayNormal;
        Assert.That(upsideDown.X, Is.EqualTo(0f).Within(1e-5f));
        Assert.That(upsideDown.Y, Is.EqualTo(1f).Within(1e-5f));

        var circle = colliders.OfType<CircleCollider>().Single();
        Assert.That(circle.Radius, Is.EqualTo(8f));
        Assert.That(circle.LocalOffset, Is.EqualTo(new Vector2(72, 48)));

        var wedge = colliders.Single(c => c.Bounds.X == 128);
        Assert.That(WorldPoints(wedge), Is.EquivalentTo(new[] { new Vector2(128, 56), new Vector2(144, 56), new Vector2(128, 48) }));
        Assert.That(SignedArea(WorldPoints(wedge)), Is.GreaterThan(0f), "a single flip must keep the polygon clockwise");
    }

    private static Vector2[] WorldPoints(Collider collider) =>
        ((Voltage.PhysicsShapes.Polygon)collider.Shape).Points.Select(p => Round(p + collider.LocalOffset)).ToArray();

    private static Vector2 Round(Vector2 v) => new(MathF.Round(v.X, 3), MathF.Round(v.Y, 3));

    // Positive for clockwise on screen (y down).
    private static float SignedArea(IReadOnlyList<Vector2> points)
    {
        var area = 0f;
        for (var i = 0; i < points.Count; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Count];
            area += a.X * b.Y - b.X * a.Y;
        }

        return area * 0.5f;
    }

    // A tileset needs a GPU to build, so the test hands the layer an asset-only runtime.
    private static void UseTileset(TilemapRenderer map, TilesetAsset asset)
    {
        const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
        var runtime = new TilesetRuntime();
        typeof(TilesetRuntime).GetProperty(nameof(TilesetRuntime.Asset))!.SetValue(runtime, asset);
        typeof(TilemapRenderer).GetField("_tileset", fields)!.SetValue(map, runtime);
        typeof(TilemapRenderer).GetField("_tilesetResolved", fields)!.SetValue(map, true);
    }
}
