using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Voltage.Project
{
	[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
	public class ProjectSettings
	{

		public static ProjectSettings Instance
		{
			get
			{
				if (_instance == null)
					_instance = new ProjectSettings();
				return _instance;
			}
			set
			{
				_instance = value;
			}
		}

		private static ProjectSettings _instance;

		/// <summary>
		/// The scene path relative to Scenes (without extension) that the game loads on startup.
		/// When empty, the game creates a default empty scene (called MainScene).
		/// </summary>
		public string InitialScene;
		public DisplaySettings Display;
		public AudioSettings Audio;
		public DesignResolutionSettings DesignResolution;
		public PhysicsSettings Physics;
		public RenderingSettings Rendering;
		public EntitySettings Entities;
		public string ContentDirectory;
		public AssetBuildSettings AssetBuild;
		public LoadingSettings Loading = new();
		public HitchDetectionSettings HitchDetection = new();

		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(List<SceneBuildRule>))]
		public List<SceneBuildRule> BuildScenes = new();

		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ProjectSettings))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(DisplaySettings))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(AudioSettings))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(DesignResolutionSettings))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(PhysicsSettings))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(RenderingSettings))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(EntitySettings))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(AssetBuildSettings))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(LoadingSettings))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(HitchDetectionSettings))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(SceneBuildRule))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(string))]
		public ProjectSettings()
		{
			InitialScene = "";
			Display = new DisplaySettings();
			Audio = new AudioSettings();
			DesignResolution = new DesignResolutionSettings();
			Physics = new PhysicsSettings();
			Rendering = new RenderingSettings();
			Entities = new EntitySettings();
			ContentDirectory = "Content";
			AssetBuild = new AssetBuildSettings();
		}

		/// <summary>Saved loading presentation, in design pixels; phases report completed work rather than elapsed time.</summary>
		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
		public class LoadingSettings
		{
			public bool Enabled = true;
			public string Label = "Loading";
			public string Font = "";
			public int Margin = 12;
			public int Sparks = 3;
			public float SparkSpeed = 1.4f;
			public Microsoft.Xna.Framework.Color TextColor = new(237, 229, 196);
			public Microsoft.Xna.Framework.Color SparkColor = new(255, 232, 74);
		}

		/// <summary>Where the game's own slow-frame detector may run. Release builds have none.</summary>
		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
		public class HitchDetectionSettings
		{
			public bool Editor = true;
			public bool DebugBuilds = true;

			/// <summary>The switch that applies to this run: <see cref="Editor"/> in the editor, <see cref="DebugBuilds"/> in a built game.</summary>
			public bool Enabled => Core.IsEditorMode ? Editor : DebugBuilds;
		}

		/// <summary>Per-scene build availability; scenes without a rule are included in both configurations.</summary>
		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
		public class SceneBuildRule
		{
			public string Scene = "";
			public bool Debug = true;
			public bool Release = true;
		}

		/// <summary>How a game build compiles the Content folder with MGCB; off by default and ignored by the editor.</summary>
		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
		public class AssetBuildSettings
		{
			public bool Enabled = false;
			public string Platform = "DesktopGL";
			public bool Compress = true;
			public bool PremultiplyAlpha = false;
			public string TextureFormat = "Color";
			public bool CompileAudio = false;

			[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(List<string>))]
			public List<string> Include = new() { "**/*" };

			[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(List<string>))]
			public List<string> Exclude = new() { "**/Voltage/**", "**/*.fx", "**/*.mgfxo" };

			[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(List<AssetBuildRule>))]
			[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(AssetBuildRule))]
			public List<AssetBuildRule> Rules = new();
		}

		/// <summary>Routes files with the listed extensions through an importer and processor, or copies or skips them; project rules override the built-in table.</summary>
		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
		public class AssetBuildRule
		{
			public string Name = "";

			[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(List<string>))]
			public List<string> Extensions = new();

			public string Action = "compile";
			public string Importer = "";
			public string Processor = "";

			[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(List<string>))]
			public List<string> Parameters = new();

			public string Assembly = "";
		}

		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
		public class DisplaySettings
		{
			public int ScreenWidth = 1280;
			public int ScreenHeight = 720;
			public bool IsFullscreen = false;
			public bool EnableVSync = true;
		}

		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
		public class AudioSettings
		{
			public float MasterVolume = 1.0f;
			public float MusicVolume = 0.8f;
			public float SFXVolume = 1.0f;
		}

		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
		public class DesignResolutionSettings
		{
			public int Width = 1280;
			public int Height = 720;
			public Scene.SceneResolutionPolicy ResolutionPolicy = Scene.SceneResolutionPolicy.BestFit;
			public int HorizontalBleed = 0;
			public int VerticalBleed = 0;
		}

		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
		public class PhysicsSettings
		{
			[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Dictionary<string, int>))]
			public Dictionary<string, int> PhysicsLayers = new()
			{
				{ "Default", 0 },
				{ "Ground", 1 }
			};
		}

		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
		public class RenderingSettings
		{
			public bool SmoothPixelArt;
			public bool SmoothPixelArtFixedFrame;

			/// <summary>Largest scale the scene itself renders at with a fixed camera frame; bigger screens upscale the result. 0 = no limit.</summary>
			public int SmoothPixelArtMaxScale = 3;
			public bool DeferredLighting;
			public Microsoft.Xna.Framework.Color AmbientLightColor = Microsoft.Xna.Framework.Color.White;
			public Microsoft.Xna.Framework.Color BackgroundClearColor =
				new Microsoft.Xna.Framework.Color(100, 149, 237, 255);

			/// <summary>1 when higher render layers draw in front. A settings file without it predates that and is migrated by the editor.</summary>
			public int RenderOrderVersion = 1;

			/// <summary>The game's default graphics backend; a player's own choice overrides it.</summary>
			public GraphicsApi GraphicsBackend = GraphicsApi.Auto;

			[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Dictionary<string, int>))]
			public Dictionary<string, int> RenderingLayers = new()
			{
				{ "Lighting", -100 },
				{ "BehindAll", -99 },
				{ "HideObject", -30 },
				{ "Background", 0 },
				{ "Entities", 1 },
				{ "Foreground", 2 },
				{ "InFrontOfAll", 30 },
				{ "UIElement", 99 }
			};
		}

		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
		public class EntitySettings
		{
			[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Dictionary<string, int>))]
			public Dictionary<string, int> EntityTags = new()
			{
				{ "Default", 0 },
				{ "Player", 1 }
			};
		}
	}
}
