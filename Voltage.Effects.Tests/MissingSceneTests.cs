using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using NUnit.Framework;

namespace Voltage.Effects.Tests;

/// <summary>Loading a scene that was left out of the build warns and keeps the running scene.</summary>
[TestFixture, NonParallelizable]
public class MissingSceneTests
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;
    private static readonly FieldInfo Instance = typeof(Core).GetField("_instance", Fields)!;
    private static readonly FieldInfo Running = typeof(Core).GetField("_scene", Fields)!;
    private object _previousCore;
    private string _previousProject, _previousScenes, _root;
    private Core _core;

    private sealed class Probe : SceneTransition
    {
        public Probe(Func<Scene> load) : base(load, false) { }
        public IEnumerator Load() => LoadNextScene();
        public bool Finished => _isNewSceneLoaded;
    }

    [SetUp]
    public void SetUp()
    {
        (_previousCore, _previousProject, _previousScenes) = (Instance.GetValue(null), Scene.ProjectDirectory, Scene.ScenesDirectory);
        _root = Directory.CreateTempSubdirectory("VoltageMissingScene").FullName;
        (Scene.ProjectDirectory, Scene.ScenesDirectory) = (_root, null);
        _core = (Core)RuntimeHelpers.GetUninitializedObject(typeof(Core));
        GC.SuppressFinalize(_core);
        Instance.SetValue(null, _core);
    }

    [TearDown]
    public void TearDown()
    {
        Instance.SetValue(null, _previousCore);
        (Scene.ProjectDirectory, Scene.ScenesDirectory) = (_previousProject, _previousScenes);
        Directory.Delete(_root, true);
    }

    [Test]
    public void A_missing_scene_warns_and_the_running_scene_stays_also_through_a_transition()
    {
        var running = (Scene)RuntimeHelpers.GetUninitializedObject(typeof(Scene));
        GC.SuppressFinalize(running);
        Running.SetValue(_core, running);
        var warnings = new List<string>();
        void Listen(Debug.LogEntry entry) { if (entry.Type == Debug.LogType.Warn) warnings.Add(entry.Message); }
        Debug.OnLogEntry += Listen;
        try
        {
            Assert.That(Scene.LoadLevel("Act 2/Intro"), Is.Null);
            var transition = new Probe(() => Scene.LoadLevel("Act 2/Intro"));
            for (var steps = transition.Load(); steps.MoveNext();) { }
            Assert.That(transition.Finished, Is.True);
        }
        finally { Debug.OnLogEntry -= Listen; }
        Assert.That(Core.Scene, Is.SameAs(running));
        Assert.That(warnings, Has.Count.EqualTo(2).And.All.Contains("[Scene not available] 'Act 2/Intro'"));
    }

    [Test]
    public void A_missing_startup_scene_still_fails() =>
        Assert.Throws<FileNotFoundException>(() => Scene.LoadLevel("Intro"));
}
