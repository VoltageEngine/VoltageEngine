using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Voltage.BitmapFonts;
using Voltage.Project;

namespace Voltage;

/// <summary>Completed pipeline phases and cooperative main-thread loading frames.</summary>
public static class SceneLoading
{
    public static bool IsActive { get; private set; }
    public static string SceneName { get; private set; }
    public static string Phase { get; private set; }
    public static string Error { get; private set; }
    public static int Percent => _progress.Percent;
    public static int FramesPresented { get; private set; }
    public static double LongestFrameGapMs { get; private set; }
    internal static bool CanPump = true;
    private static SceneLoadProgress _progress = new();
    private static long _lastFrame;
    private static bool _pumping;
    private static bool _windowPumpAvailable = true;
    internal static int MainThreadId;
    private static Batcher _batcher;
    private static BitmapFont _font;
    private static string _fontPath;
    private static Scene _target;
    private static bool _updated;
    private static bool _playable;
#if DEBUG
    private static readonly bool ShowDetails = true;
#else
    private static readonly bool ShowDetails = false;
#endif
    private static readonly string[] Phases = { "Reading scene", "Deserializing scene", "Scene settings", "Previous scene teardown", "Constructing entities", "Preparing scene", "Activating components", "First frame" };

    internal static void Begin(string scene)
    {
        SceneName = scene; Error = null; Phase = Phases[0];
        _progress = new SceneLoadProgress(); _target = null; _updated = _playable = false;
        FramesPresented = 0; LongestFrameGapMs = 0; _lastFrame = 0;
        IsActive = true;
        Pulse(true);
    }

    internal static void Target(Scene scene) => _target = scene;
    internal static bool IsTarget(Scene scene) => IsActive && scene == _target;
    internal static void CompletePhase(int phase)
    {
        if (!IsActive) return;
        _progress.CompletePhase(phase);
        Phase = Phases[_progress.CompletedPhases];
        Pulse();
    }
    internal static void Items(int phase, int completed, int total)
    {
        if (!IsActive || total <= 0) return;
        _progress.Items(phase, completed, total);
        Phase = Phases[Math.Clamp(phase, 0, 7)];
        Pulse();
    }
    internal static void Updated(Scene scene)
    {
        if (!IsTarget(scene)) return;
        _updated = true;
        _progress.MarkUpdated();
        CompletePhase(6);
    }
    internal static void Drawn(Scene scene)
    {
        if (!IsTarget(scene) || !_updated) return;
        _progress.MarkPresented();
        Phase = Error == null ? "Ready" : "Failed"; IsActive = false; _playable = true;
        scene.Content.ReleaseLoadingSources();
        SceneLoadDiagnostics.Drawn(scene);
        ReclaimLoadMemory();
    }

    private static long _reclaimAt;

    /// <summary>How long the last reclaim blocked the game thread, in milliseconds.</summary>
    public static double LastReclaimMs { get; private set; }

    /// <summary>Reclaims shortly from now, once whatever is being torn down has been let go (the editor's Stop).</summary>
    public static void ReclaimLoadMemorySoon() => _reclaimAt = Environment.TickCount64 + 1000;

    internal static void ReclaimIfDue()
    {
        if (_reclaimAt == 0 || IsActive || Environment.TickCount64 < _reclaimAt) return;
        ReclaimLoadMemory();
    }

    /// <summary>
    /// Loading decodes and flattens far more pixel data than the scene keeps. This drops the decoded sources and
    /// closes the gaps they leave in the large object heap, which the runtime never does by itself.
    /// </summary>
    public static void ReclaimLoadMemory()
    {
        _reclaimAt = 0;
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        (Core.Audio?.Backend as Voltage.Audio.SoftwareMixingAudioBackend)?.ReleaseIdleClips();
        Voltage.Aseprite.AsepriteFile.TrimIdlePixels(false, all: true);
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        // Textures the previous scene's scripts made and never disposed are only freed by their finalizers.
        GC.WaitForPendingFinalizers();
        LastReclaimMs = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }
    internal static void Fail(string error)
    {
        if (!IsActive) return;
        error = Error ?? error;
        _progress.Fail(error);
        Error = error; Phase = "Failed"; IsActive = false;
        _target?.Content.ReleaseLoadingSources();
        SceneLoadDiagnostics.Fail(error);
    }

    /// <summary>Ends the load with the step, object and code that threw; <see cref="RenderErrorLog"/> keeps the full stack.</summary>
    internal static void Fail(Exception ex) { if (IsActive) Fail(Describe(ex)); }

    /// <summary>Records an error the load survives; <paramref name="where"/> names the object and component, or the file.</summary>
    internal static void ReportError(string where, Exception ex)
    {
        if (!IsActive) return;
        ex.Data[RenderErrorLog.Where] ??= where;
        RenderErrorLog.Report(ex, "Loading " + SceneName);
        string error = Describe(ex);
        Error ??= error;
        _progress.Fail(error);
        SceneLoadDiagnostics.RecordError(error);
    }

    private static string Describe(Exception ex)
    {
        // "   at Game.Scripts.Door.Open() in ..." gives "Door.Open".
        string frame = (ex.StackTrace ?? "").Split('\n')[0];
        int end = frame.IndexOf('(');
        string[] names = (end < 0 ? frame : frame.Substring(0, end)).Trim().Split('.');
        string thrower = names.Length < 2 ? "" : " in " + names[^2] + "." + names[^1];
        string where = ex.Data[RenderErrorLog.Where] is string known ? "\nWhere: " + known : "";
        return "Step: " + Phase + where + "\nError: " + ex.Message + " (" + ex.GetType().Name + thrower + ")";
    }

    public static System.Text.Json.Nodes.JsonObject Status() => new()
    {
        ["active"] = IsActive, ["scene"] = SceneName, ["stage"] = Phase,
        ["percent"] = Percent, ["completedPhases"] = _progress.CompletedPhases,
        ["totalPhases"] = SceneLoadProgress.PhaseCount, ["ready"] = _progress.Ready,
        ["pendingEntities"] = _target?.Entities.EntitiesToAdd.Count ?? 0,
        ["pendingComponents"] = _target?.Entities.HasPendingStartupComponents ?? false,
        ["error"] = Error, ["framesPresented"] = FramesPresented, ["longestFrameGapMs"] = LongestFrameGapMs
    };

    /// <summary>Refreshes the small loading display without running gameplay or moving GPU work off thread.</summary>
    public static void Pulse(bool force = false)
    {
        if (!IsActive || !CanPump || _pumping || Core.IsEditorMode || Graphics.Instance == null || Environment.CurrentManagedThreadId != MainThreadId) return;
        long now = Stopwatch.GetTimestamp();
        double gap = _lastFrame == 0 ? 0 : (now - _lastFrame) * 1000.0 / Stopwatch.Frequency;
        if (!force && _lastFrame != 0 && gap < 80) return;
        _pumping = true;
        try
        {
            var device = Core.GraphicsDevice;
            var targets = device.GetRenderTargets();
            var viewport = device.Viewport;
            try
            {
                using var presentationTiming = SceneLoadDiagnostics.Measure("loading.display");
                if (_windowPumpAvailable)
                {
                    try { PumpWindowEvents(); }
                    catch (DllNotFoundException) { _windowPumpAvailable = false; }
                    catch (EntryPointNotFoundException) { _windowPumpAvailable = false; }
                }
                device.SetRenderTarget(null);
                device.Clear(ProjectSettings.Instance.Rendering.BackgroundClearColor);
                if (TransitionPresentation != null) TransitionPresentation.Render(Graphics.Instance.Batcher);
                else Draw();
                Core.Instance.PresentLoadingFrame();
                device.Present();
                FramesPresented++;
                long presented = Stopwatch.GetTimestamp();
                if (_lastFrame != 0) LongestFrameGapMs = Math.Max(LongestFrameGapMs, (presented - _lastFrame) * 1000.0 / Stopwatch.Frequency);
                _lastFrame = presented;
            }
            finally
            {
                device.SetRenderTargets(targets);
                device.Viewport = viewport;
            }
        }
        finally { _pumping = false; }
    }

    internal static void Draw()
    {
        if (TransitionPresentation != null) return;
        var settings = ProjectSettings.Instance.Loading;
        if (!settings.Enabled || Graphics.Instance == null || Core.IsEditorMode) return;
        // A failed load has the screen to itself. Over a running game the error is one line, and only in Debug builds.
        bool failed = Error != null && !IsActive && !_playable, survived = Error != null && _playable;
        if (survived && !ShowDetails) return;
        if (_font == null || _fontPath != settings.Font)
        {
            _fontPath = settings.Font;
            try { _font = string.IsNullOrWhiteSpace(_fontPath) ? Graphics.Instance.BitmapFont : Core.Content.LoadBitmapFont(_fontPath); }
            catch (Exception ex) { Debug.Warn("Loading font: " + ex.Message); _font = Graphics.Instance.BitmapFont; }
        }
        _batcher ??= new Batcher(Core.GraphicsDevice);
        var size = Core.GraphicsDevice.PresentationParameters;
        Core.GraphicsDevice.Viewport = new Viewport(0, 0, size.BackBufferWidth, size.BackBufferHeight);
        float scale = Math.Max(1, (float)Math.Floor(size.BackBufferHeight / (float)Math.Max(1, ProjectSettings.Instance.DesignResolution.Height)));
        float width = size.BackBufferWidth - settings.Margin * scale * 2;
        string label = settings.Label + " " + Percent + "%";
        if (survived) label = SceneName + " loaded with an error. " + Error;
        label = label.Replace('\n', ' ');
        if (failed) label = _font.WrapText(ShowDetails ? "Load failed: " + SceneName + "\n" + Error + "\nDetails: " + RenderErrorLog.DisplayPath :
            "Couldn't load this level.\nDetails were saved to " + RenderErrorLog.DisplayPath, width / scale).TrimEnd();
        label = label.Replace("\r", "");
        var characters = label.ToCharArray();
        for (int i = 0; i < characters.Length; i++) if (characters[i] != '\n' && !_font.ContainsCharacter(characters[i])) characters[i] = _font.ContainsCharacter('?') ? '?' : ' ';
        label = new string(characters);
        while (!failed && label.Length > 3 && _font.MeasureString(label).X * scale > width) label = label.Substring(0, label.Length - 1);
        var measure = _font.MeasureString(label) * scale;
        var position = new Vector2(size.BackBufferWidth - measure.X - settings.Margin * scale, size.BackBufferHeight - measure.Y - settings.Margin * scale);
        position.X = Math.Max(settings.Margin * scale, position.X);
        _batcher.Begin(BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
        _font.DrawInto(_batcher, label, position + new Vector2(scale), Color.Black, 0, Vector2.Zero, new Vector2(scale), SpriteEffects.None, 0);
        _font.DrawInto(_batcher, label, position, settings.TextColor, 0, Vector2.Zero, new Vector2(scale), SpriteEffects.None, 0);
        double seconds = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        for (int i = 0; Error == null && i < Math.Clamp(settings.Sparks, 0, 8); i++)
        {
            float life = (float)((seconds * settings.SparkSpeed + i * 0.31) % 1);
            var spark = position + new Vector2(-8 - life * 10, 5 - life * 7 + i * 2) * scale;
            _batcher.DrawRect((float)Math.Round(spark.X), (float)Math.Round(spark.Y), scale, scale, settings.SparkColor * (1 - life));
        }
        _batcher.End();
    }

    private static SceneTransition TransitionPresentation => Error == null &&
        Core.Instance?.SceneTransition is { HideLoadingScreen: true, PreviousSceneRender: { IsDisposed: false } } transition
            ? transition : null;

    [DllImport("SDL2", EntryPoint = "SDL_PumpEvents", CallingConvention = CallingConvention.Cdecl)]
    private static extern void PumpWindowEvents();

}
