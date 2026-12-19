using System.Reflection;
using NUnit.Framework;

namespace Voltage.Effects.Tests;

/// <summary>A failed scene load says which step, object and component broke, and the log keeps the stack.</summary>
[TestFixture, NonParallelizable]
public class LoadErrorTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private sealed class BrokenDoor : Component
    {
        public override void OnRemovedFromEntity() => throw new InvalidOperationException("no hinge");
    }

    private static void Call(Type type, object target, string name, params object[] args) =>
        type.GetMethod(name, Members, args.Select(a => a.GetType()).ToArray())!
            .Invoke(target, Members | BindingFlags.DoNotWrapExceptions, null, args, null);

    [Test]
    public void The_log_lives_in_the_players_config_folder_on_every_system()
    {
        string folder = OperatingSystem.IsWindows() ? @"%AppData%\" : OperatingSystem.IsMacOS() ? "~/Library/Application Support/" : "~/.config/";
        string shown = (string)typeof(RenderErrorLog).GetProperty("DisplayPath", Members)!.GetValue(null);
        Assert.That(Path.IsPathRooted(RenderErrorLog.Path));
        Assert.That(shown, Does.StartWith(folder).And.EndsWith("render-errors.log"));
    }

    [Test]
    public void A_crash_while_the_old_scene_closes_names_the_object_and_component()
    {
        string root = Directory.CreateTempSubdirectory("VoltageLoadError").FullName, log = RenderErrorLog.Path;
        // Other fixtures leave a disposed device behind, so nothing may draw a loading frame here.
        var pump = typeof(SceneLoading).GetField("CanPump", Members)!;
        pump.SetValue(null, false);
        RenderErrorLog.Path = Path.Combine(root, "Game", "render-errors.log");
        try
        {
            var entity = new Entity("Front door");
            entity.AddComponent(new BrokenDoor());
            Call(typeof(ComponentList), entity.Components, "CommitPendingAdditions");
            var error = Assert.Throws<InvalidOperationException>(() => entity.Components.RemoveAllComponents());

            Call(typeof(SceneLoading), null, "Begin", "A1_S1");
            for (int phase = 0; phase < 3; phase++) Call(typeof(SceneLoading), null, "CompletePhase", phase);
            RenderErrorLog.Report(error, "Core.Update");
            Call(typeof(SceneLoading), null, "Fail", error);

            Assert.That(SceneLoading.Error, Is.EqualTo("Step: Previous scene teardown\nWhere: Front door > BrokenDoor.OnRemovedFromEntity\n" +
                "Error: no hinge (InvalidOperationException in BrokenDoor.OnRemovedFromEntity)"));
            string written = File.ReadAllText(RenderErrorLog.Path);
            Assert.That(written, Does.Contain("Core.Update, Front door > BrokenDoor.OnRemovedFromEntity").And.Contain("   at "));
        }
        finally
        {
            typeof(SceneLoading).GetProperty("Error")!.SetValue(null, null);
            typeof(SceneLoading).GetProperty("IsActive")!.SetValue(null, false);
            pump.SetValue(null, true);
            RenderErrorLog.Path = log;
            Directory.Delete(root, true);
        }
    }
}
