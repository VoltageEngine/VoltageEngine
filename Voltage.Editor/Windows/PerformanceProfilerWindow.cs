using Voltage.Editor.Builders;
using Voltage.Editor.ProjectFile;
using Voltage.Editor.Utils;
using System;
using System.IO;
using ImGuiNET;
using Voltage.Project;
using Voltage.Utils;
using Num = System.Numerics;

namespace Voltage.Editor.Windows
{
	/// <summary>
	/// Live view of runtime performance and the project's hitch detection switches: frame rate / frame time (with a rolling graph), managed-heap
	/// size and GC counts, and renderer/scene stats (draw calls, entities, renderers, renderables).
	/// </summary>
	public class PerformanceProfilerWindow
	{
		public bool IsOpen;

		private static readonly Num.Vector4 Muted = new(0.6f, 0.6f, 0.6f, 1f);
		private static readonly Num.Vector4 Green = new(0.3f, 1f, 0.4f, 1f);
		private static readonly Num.Vector4 Amber = new(1f, 0.8f, 0.2f, 1f);
		private static readonly Num.Vector4 Red = new(1f, 0.3f, 0.3f, 1f);

		// Ring buffer of recent frame times (ms) for the PlotLines graph.
		private const int HistorySize = 120;
		private readonly float[] _frameTimes = new float[HistorySize];
		private int _historyHead;

		public void Draw()
		{
			if (!IsOpen)
				return;

			EditorLayout.WindowSize(new Num.Vector2(540, 520), ImGuiCond.FirstUseEver);
			if (!Gui.Begin("Performance Profiler ###PerformanceProfiler", ref IsOpen))
			{
				Gui.End();
				return;
			}

			// Unscaled delta so pausing / time-scaling the game doesn't skew the reading.
			var dtMs = Time.UnscaledDeltaTime * 1000f;
			_frameTimes[_historyHead] = dtMs;
			_historyHead = (_historyHead + 1) % HistorySize;

			var fps = dtMs > 0.0001f ? 1000f / dtMs : 0f;
			var color = fps < 30f ? Red : fps < 55f ? Amber : Green;

			Voltage.Editor.Utils.ImGuiSafe.TextWrappedColoredSafe(color, $"{fps:0} FPS");
			ImGui.SameLine();
			Voltage.Editor.Utils.ImGuiSafe.TextWrappedColoredSafe(color, $"({dtMs:0.00} ms)");
			Tip("Frames per second and the time for the last frame, from the engine's UNSCALED delta - pausing or\n" +
				"time-scaling the game doesn't skew it. Green >= 55 FPS, amber >= 30, red below 30.");

			// Reorder the ring buffer oldest -> newest so the graph scrolls left.
			var ordered = new float[HistorySize];
			for (var i = 0; i < HistorySize; i++)
				ordered[i] = _frameTimes[(_historyHead + i) % HistorySize];

			ImGui.PlotLines("##frametime", ref ordered[0], HistorySize, 0,
				"frame time (ms)", 0f, 50f, new Num.Vector2(-1f, 70f));

			ImGui.Spacing();
			ImGui.Separator();

			var managedMb = GC.GetTotalMemory(false) / (1024f * 1024f);
			Voltage.Editor.Utils.ImGuiSafe.TextWrappedSafe($"Managed heap: {managedMb:0.0} MB");
			Tip("Managed (GC) heap size only - native buffers (audio, textures, MonoGame) are NOT included, so this\n" +
				"reads lower than the OS process memory. Watch for steady growth, which signals a leak.");
			Voltage.Editor.Utils.ImGuiSafe.TextWrappedSafe($"GC collections  gen0: {GC.CollectionCount(0)}  gen1: {GC.CollectionCount(1)}  gen2: {GC.CollectionCount(2)}");
			Tip("Cumulative GC count per generation since launch - these only ever go UP; that is expected, not a\n" +
				"leak. Gen0 (short-lived garbage) climbs fastest, gen1 slower. A leak shows as rising heap, not as\n" +
				"rising counts. The one to watch is gen2 (full, expensive collections) climbing frequently.");

			ImGui.Spacing();
			ImGui.Separator();

			// DrawCount comes from MonoGame's per-frame graphics metrics.
			var gd = Core.GraphicsDevice;
			if (gd != null)
			{
				Voltage.Editor.Utils.ImGuiSafe.TextWrappedSafe($"Draw calls: {gd.Metrics.DrawCount}");
				Tip("GPU draw calls last frame (MonoGame's metric). Fewer is better; batching sprites into one\n" +
					"material/texture keeps this down. A sudden spike usually means a batch broke.");
			}

			var scene = Core.Scene;
			if (scene != null)
			{
				Voltage.Editor.Utils.ImGuiSafe.TextWrappedSafe($"Entities: {scene.Entities.Count}");
				Tip("Entities in the active scene.");
				Voltage.Editor.Utils.ImGuiSafe.TextWrappedSafe($"Renderers: {scene._renderers.Length}");
				Tip("Renderer passes on the scene (e.g. the default renderer, a deferred-lighting renderer). Each is\n" +
					"a separate pass over the renderables it owns.");
				Voltage.Editor.Utils.ImGuiSafe.TextWrappedSafe($"Renderables: {scene.RenderableComponents.Count}");
				Tip("Renderable components submitted for drawing (sprites, tilemaps, particles, etc.).");
			}
			else
			{
				Voltage.Editor.Utils.ImGuiSafe.TextWrappedColoredSafe(Muted, "No active scene.");
			}

			ImGui.Spacing();
			ImGui.PushStyleColor(ImGuiCol.Text, Muted);
			ImGui.TextWrapped("Frame time uses the engine's unscaled delta. Green >= 55 FPS, amber >= 30, red below 30.");
			ImGui.PopStyleColor();

			DrawHitchDetection();

			Gui.End();
		}

		private static void DrawHitchDetection()
		{
			ImGui.Spacing();
			ImGui.Separator();

			var project = ProjectManager.Instance.CurrentProject;
			if (project == null)
			{
				ImGuiSafe.TextWrappedColoredSafe(Muted, "Hitch detection: open a project to change it.");
				return;
			}

			ImGuiSafe.TextWrappedSafe("Hitch detection (?)");
			Tip("A hitch is one frame that takes much longer than the frames around it. You see it as a short freeze or stutter.\n" +
				"When this is on, the game can record each hitch while you play. Release builds never do.");

			var settings = ProjectSettings.Instance.HitchDetection ??= new ProjectSettings.HitchDetectionSettings();
			var changed = Gui.Checkbox("In the Editor", ref settings.Editor);
			Tip("While playing in the editor. Takes effect at once.");
			changed |= Gui.Checkbox("In Debug builds", ref settings.DebugBuilds);
			Tip("In Debug builds of the game. Takes effect in the next build.");
			if (!changed)
				return;

			try { AssetBuildSettingsStore.Save(project); }
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				Debug.Error($"Hitch detection setting not saved: {ex.Message}");
			}
		}

		private static void Tip(string text)
		{
			if (ImGui.IsItemHovered())
				ImGuiSafe.SetTooltipSafe(text);
		}
	}
}
