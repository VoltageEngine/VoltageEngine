using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Voltage;
using Voltage.Data;
using Voltage.Systems;
using Voltage.Textures;
using Voltage.Utils;
using Voltage.Utils.Collections;
using Voltage.Utils.Extensions;

namespace Voltage;

public partial class Scene
{
	public enum SceneResolutionPolicy
	{
		/// <summary>
		/// Default. RenderTarget matches the screen size
		/// </summary>
		None,

		/// <summary>
		/// The entire application is visible in the specified area without trying to preserve the original aspect ratio.
		/// Distortion can occur, and the application may appear stretched or compressed.
		/// </summary>
		ExactFit,

		/// <summary>
		/// The entire application fills the specified area, without distortion but possibly with some cropping,
		/// while maintaining the original aspect ratio of the application.
		/// </summary>
		NoBorder,

		/// <summary>
		/// Pixel perfect version of NoBorder. Scaling is limited to integer values.
		/// </summary>
		NoBorderPixelPerfect,

		/// <summary>
		/// The entire application is visible in the specified area without distortion while maintaining the original
		/// aspect ratio of the application. Borders can appear on two sides of the application.
		/// </summary>
		ShowAll,

		/// <summary>
		/// Pixel perfect version of ShowAll. Scaling is limited to integer values.
		/// </summary>
		ShowAllPixelPerfect,

		/// <summary>
		/// The application takes the height of the design resolution size and modifies the width of the internal
		/// canvas so that it fits the aspect ratio of the device.
		/// no distortion will occur however you must make sure your application works on different
		/// aspect ratios
		/// </summary>
		FixedHeight,

		/// <summary>
		/// Pixel perfect version of FixedHeight. Scaling is limited to integer values.
		/// </summary>
		FixedHeightPixelPerfect,

		/// <summary>
		/// The application takes the width of the design resolution size and modifies the height of the internal
		/// canvas so that it fits the aspect ratio of the device.
		/// no distortion will occur however you must make sure your application works on different
		/// aspect ratios
		/// </summary>
		FixedWidth,

		/// <summary>
		/// Pixel perfect version of FixedWidth. Scaling is limited to integer values.
		/// </summary>
		FixedWidthPixelPerfect,

		/// <summary>
		/// The application takes the width and height that best fits the design resolution with optional cropping inside of the "bleed area"
		/// and possible letter/pillar boxing. Works just like ShowAll except with horizontal/vertical bleed (padding). Gives you an area much
		/// like the old TitleSafeArea. Example: if design resolution is 1348x900 and bleed is 148x140 the safe area would be 1200x760 (design
		/// resolution - bleed).
		/// </summary>
		BestFit,

		/// <summary>Integer-sized art pixels with motion at display-pixel precision.</summary>
		SmoothPixelPerfect
	}

	[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(SceneData))]
	public SceneData SceneData;

	/// <summary>
	/// The scene's display name, taken from its .vscene metadata (e.g. "Main Scene").
	/// This is for showing to users; it may differ from the level file name. To reload a scene
	/// use <see cref="LevelName"/> / <see cref="ReloadCurrentLevel"/> instead.
	/// </summary>
	public string Name => SceneData?.Name;

	/// <summary>
	/// The level key relative to the project root, without extension (e.g. "Act 1/Room").
	/// Returns null if the scene was not loaded from a file.
	/// Pass this to <see cref="LoadLevel"/> to load/reload the same level.
	/// </summary>
	public string LevelName => string.IsNullOrEmpty(SceneData?.FilePath) ? null :
		System.IO.Path.ChangeExtension(System.IO.Path.GetRelativePath(
			ProjectDirectory ?? ScenesDirectory ?? System.AppContext.BaseDirectory,
			SceneData.FilePath), null).Replace('\\', '/');

	/// <summary>
	/// default scene Camera
	/// </summary>
	public Camera Camera;

	/// <summary>
	/// clear color that is used in preRender to clear the screen
	/// </summary>
	public Color ClearColor = Color.CornflowerBlue;

	/// <summary>Editor-only stand-in for ClearColor, never serialized. Null means use ClearColor.</summary>
	public Color? ClearColorOverride;

	public Color EffectiveClearColor => ClearColorOverride ?? ClearColor;

	/// <summary>
	/// clear color for the final render of the RenderTarget to the framebuffer
	/// </summary>
	public Color LetterboxColor = Color.Black;

	/// <summary>
	/// SamplerState used for the final draw of the RenderTarget to the framebuffer
	/// </summary>
	public SamplerState SamplerState = Core.DefaultSamplerState;

	/// <summary>
	/// Scene-specific ContentManager. Use it to load up any resources that are needed only by this scene. If you have global/multi-scene
	/// resources you can use Core.contentManager to load them since Voltage will not ever unload them.
	/// </summary>
	public readonly VoltageContentManager Content;

	/// <summary>
	/// global toggle for PostProcessors
	/// </summary>
	public bool EnablePostProcessing = true;

	/// <summary>
	/// The list of entities within this Scene
	/// </summary>
	public readonly EntityList Entities;

	/// <summary>
	/// Manages a list of all the RenderableComponents that are currently on the Scene's Entities
	/// </summary>
	public readonly RenderableComponentList RenderableComponents;

	/// <summary>
	/// gets the size of the sceneRenderTarget
	/// </summary>
	/// <value>The size of the scene render texture.</value>
	public Point SceneRenderTargetSize =>
		new(_sceneRenderTarget.Bounds.Width, _sceneRenderTarget.Bounds.Height);

	/// <summary>
	/// accesses the main scene RenderTarget. Some Renderers that use multiple RenderTargets may need to render into them first and then
	/// render the result into the sceneRenderTarget.
	/// </summary>
	/// <value>The scene render target.</value>
	public RenderTarget2D SceneRenderTarget => _sceneRenderTarget;

	/// <summary>
	/// if the ResolutionPolicy is pixel perfect this will be set to the scale calculated for it
	/// </summary>
	public int PixelPerfectScale = 1;
	public int PixelArtRenderScale { get; private set; } = 1;
	public bool UsesSmoothPixelArt => _resolutionPolicy == SceneResolutionPolicy.SmoothPixelPerfect ||
		Voltage.Project.ProjectSettings.Instance?.Rendering?.SmoothPixelArt == true &&
		(_resolutionPolicy == SceneResolutionPolicy.BestFit || _resolutionPolicy == SceneResolutionPolicy.ShowAll ||
		 _resolutionPolicy == SceneResolutionPolicy.ShowAllPixelPerfect);
	private Point? _pixelArtViewportSize;
	private bool _pixelArtViewportDirty;

	/// <summary>Override the available presentation area for an embedded preview.</summary>
	public void SetPixelArtViewportSize(Point? size)
	{
		if (_pixelArtViewportSize == size) return;
		_pixelArtViewportSize = size;
		_pixelArtViewportDirty = true;
	}

	/// <summary>
	/// the final render to the screen can be deferred to this delegate if set. This is really only useful for cases where the final render
	/// might need a full screen size effect even though a small back buffer is used.
	/// </summary>
	/// <value>The final render delegate.</value>
	public IFinalRenderDelegate FinalRenderDelegate
	{
		set
		{
			_finalRenderDelegate?.Unload();
			_finalRenderDelegate = value;
			_finalRenderDelegate?.OnAddedToScene(this);
		}
		get => _finalRenderDelegate;
	}

	private IFinalRenderDelegate _finalRenderDelegate;

	#region SceneResolutionPolicy private fields

	/// <summary>
	/// default resolution size used for all scenes
	/// </summary>
	private static Point _defaultDesignResolutionSize;

	/// <summary>
	/// default bleed size for <see cref="SceneResolutionPolicy.BestFit"/> resolution policy
	/// </summary>
	private static Point _defaultDesignBleedSize;

	/// <summary>
	/// default resolution policy used for all scenes
	/// </summary>
	private static SceneResolutionPolicy _defaultSceneResolutionPolicy = SceneResolutionPolicy.None;

	/// <summary>
	/// resolution policy used by the scene
	/// </summary>
	private SceneResolutionPolicy _resolutionPolicy;

	/// <summary>
	/// design resolution size used by the scene
	/// </summary>
	private Point _designResolutionSize;

	/// <summary>
	/// bleed size for <see cref="SceneResolutionPolicy.BestFit"/> resolution policy
	/// </summary>
	private Point _designBleedSize;

	/// <summary>
	/// this gets setup based on the resolution policy and is used for the final blit of the RenderTarget
	/// </summary>
	private Rectangle _finalRenderDestinationRect;

	#endregion

	private RenderTarget2D _sceneRenderTarget;
	private RenderTarget2D _destinationRenderTarget;
	private Action<Texture2D> _screenshotRequestCallback;
	private readonly Dictionary<string, List<Delegate>> _entityAddedByNameCallbacks = new();
	private readonly Dictionary<int, List<Delegate>> _entityAddedByTagCallbacks = new();
	private readonly Dictionary<Type, List<Delegate>> _componentAddedCallbacks = new();

	internal readonly FastList<SceneComponent> _sceneComponents = new();
	internal readonly FastList<Renderer> _renderers = new();
	internal readonly FastList<Renderer> _afterPostProcessorRenderers = new();
	internal readonly FastList<PostProcessor> _postProcessors = new();

	public bool DidSceneBegin => _didSceneBegin;
	private bool _didSceneBegin;
	public bool DidAllEntitiesLoad => _didAllEntitiesLoad;
	private bool _didAllEntitiesLoad;


	#region Events

	public static event Action OnSceneBegin;
	public static event Action OnFinishedAddingEntities;

	public void InvokeFinishedAddingEntities()
	{
		_didAllEntitiesLoad = true;
		OnFinishedAddingEntities?.Invoke();
	}

	public void InvokeSceneBegin()
	{
		OnSceneBegin?.Invoke();
	}

	#endregion

	public Scene()
	{
		_didAllEntitiesLoad = false;
		Entities = new EntityList(this);
		RenderableComponents = new RenderableComponentList();
		Content = new VoltageContentManager();
		var cameraEntity = SimpleCreateEntity<EntityData>("Camera (Main)", Entity.InstanceType.SceneRequired);
		Camera = cameraEntity.AddComponent(new Camera());

		// setup our resolution policy. we'll commit it in begin
		_resolutionPolicy = _defaultSceneResolutionPolicy;
		_designResolutionSize = _defaultDesignResolutionSize;
		_designBleedSize = _defaultDesignBleedSize;
	}
	
	#region Scene lifecycle

	/// <summary>
	/// override this in Scene subclasses. this will be called when Core sets this scene as the active scene.
	/// </summary>
	public virtual void OnStart()
	{
	}

	public virtual void Begin()
	{
		using var beginTiming = SceneLoadDiagnostics.Measure("scene.begin", LevelName);
		// Load entities from SceneData AFTER the scene is set as active
		if (SceneData != null && SceneData.Entities != null && SceneData.Entities.Count > 0)
		{
			LoadSceneEntitiesData();
		}

		// Load SceneComponents from SceneData (scene-scoped script components)
		if (SceneData != null && SceneData.SceneComponents != null && SceneData.SceneComponents.Count > 0)
		{
			LoadSceneComponentsData();
		}

		if (_renderers.Length == 0)
		{
			var rendering = Project.ProjectSettings.Instance?.Rendering;
			// The UIElement layer draws after post-processing, so screen shaders (glitches, distortion,
			// colour passes) never touch menus or HUD. Effects that should distort UI belong on another layer.
			int[] ui = rendering != null && rendering.RenderingLayers.TryGetValue("UIElement", out var uiLayer) ? new[] { uiLayer } : Array.Empty<int>();
			if (rendering?.DeferredLighting == true)
			{
				var world = new List<int>();
				var overlays = new List<int>();
				foreach (var layer in rendering.RenderingLayers)
				{
					if (layer.Key == "Lighting" || layer.Key == "UIElement") continue;
					if (layer.Key == "InFrontOfAll") overlays.Add(layer.Value);
					else world.Add(layer.Value);
				}
				AddRenderer(new DeferredLighting.DeferredLightingRenderer(0, Project.RenderLayer.GetRenderLayer("Lighting"), SamplerState.PointClamp, world.ToArray())
					.SetAmbientColor(rendering.AmbientLightColor).SetClearColor(EffectiveClearColor));
				AddRenderer(new RenderLayerRenderer(1, overlays.ToArray()));
			}
			else AddRenderer(new RenderLayerExcludeRenderer(0, ui));
			if (ui.Length > 0) AddRenderer(new RenderLayerRenderer(2, ui) { WantsToRenderAfterPostProcessors = true });
		}

		Physics.Reset();

		// prep our render textures
		UpdateResolutionScaler();
		Core.GraphicsDevice.SetRenderTarget(_sceneRenderTarget);
		Core.Emitter.AddObserver(CoreEvents.GraphicsDeviceReset, OnGraphicsDeviceReset);
		Core.Emitter.AddObserver(CoreEvents.OrientationChanged, OnOrientationChanged);

		_didSceneBegin = true;
		OnStart();
		InvokeSceneBegin();
		SceneLoading.CompletePhase(5);
	}

	public virtual void End()
	{
		using var endTiming = SceneLoadDiagnostics.Measure("scene.teardown", LevelName);
		_didSceneBegin = false;

		// we kill Renderers and PostProcessors first since they rely on Entities
		for (var i = 0; i < _renderers.Length; i++)
		{
			_renderers.Buffer[i].Unload();
			_renderers.Buffer[i].Scene = null;
		}

		for (var i = 0; i < _afterPostProcessorRenderers.Length; i++)
		{
			_afterPostProcessorRenderers.Buffer[i].Unload();
			_afterPostProcessorRenderers.Buffer[i].Scene = null;
		}

		for (var i = 0; i < _postProcessors.Length; i++)
			_postProcessors.Buffer[i].Unload();

		// now we can remove the Entities and finally the SceneComponents
		Core.Emitter.RemoveObserver(CoreEvents.GraphicsDeviceReset, OnGraphicsDeviceReset);
		Core.Emitter.RemoveObserver(CoreEvents.OrientationChanged, OnOrientationChanged);
		Entities.RemoveAllEntities();

		for (var i = 0; i < _sceneComponents.Length; i++)
			_sceneComponents.Buffer[i].OnRemovedFromScene();
		_sceneComponents.Clear();

		Camera = null;
		Content.Dispose();

		// Content.Dispose() just freed the tileset atlases loaded through this scene's ContentManager; drop the
		// static TilesetRuntime cache entries that point at them so a reload doesn't sample a disposed texture, so we can 
		// preview a loaded animation tile correctly
		Voltage.Tilesets.TilesetRuntime.DropSceneOwned();

		Core.GraphicsDevice.SetRenderTarget(null);
		_sceneRenderTarget.Dispose();
		Physics.Clear();

		if (_destinationRenderTarget != null)
			_destinationRenderTarget.Dispose();

		Unload();
	}

	/// <summary>
	/// override this in Scene subclasses and do any unloading necessary here. this is called when Core removes this scene from the active slot.
	/// </summary>
	public virtual void Unload()
	{
	}

	/// <summary>
	/// If in EditMode, will only update the Transform of entities
	/// </summary>
	public virtual void Update()
	{
		// we set the RenderTarget here so that the Viewport will match the RenderTarget properly
		Core.GraphicsDevice.SetRenderTarget(_sceneRenderTarget);

		// update our lists in case they have any changes
		Entities.UpdateLists();

		// update our SceneComponents — these are gameplay-level services, so they are frozen
		// while paused. UI entity components still update (handled in ComponentList.Update).
		if (!Core.IsPauseMode)
			for (var i = _sceneComponents.Length - 1; i >= 0; i--)
				if (_sceneComponents.Buffer[i].Enabled)
					_sceneComponents.Buffer[i].Update();

		// update our Entities
		Entities.Update();

		// we update our renderables after entity.update in case any new Renderables were added
		RenderableComponents.UpdateLists();
	}

	internal void Render()
	{
		if (_pixelArtViewportDirty)
		{
			_pixelArtViewportDirty = false;
			UpdateResolutionScaler();
			Camera.ForceMatrixUpdate();
		}
		if (_renderers.Length == 0)
		{
			Debug.Error("There are no Renderers in the Scene!");
			return;
		}

		// Renderers should always have those that require a RenderTarget first. They clear themselves and set themselves as
		// the current RenderTarget when they render. If the first Renderer wants the sceneRenderTarget we set and clear it now.
		if (_renderers[0].WantsToRenderToSceneRenderTarget)
		{
			Core.GraphicsDevice.SetRenderTarget(_sceneRenderTarget);
			Core.GraphicsDevice.Clear(EffectiveClearColor);
		}


		var lastRendererHadRenderTarget = false;
		for (var i = 0; i < _renderers.Length; i++)
		{
			// MonoGame follows the XNA implementation so it will clear the entire buffer if we change the render target even if null.
			// Because of that, we track when we are done with our RenderTargets and clear the scene at that time.
			if (lastRendererHadRenderTarget && _renderers.Buffer[i].WantsToRenderToSceneRenderTarget)
			{
				Core.GraphicsDevice.SetRenderTarget(_sceneRenderTarget);
				Core.GraphicsDevice.Clear(EffectiveClearColor);

				// force a Camera matrix update to account for the new Viewport size
				if (_renderers.Buffer[i].Camera != null)
					_renderers.Buffer[i].Camera.ForceMatrixUpdate();
				Camera.ForceMatrixUpdate();
			}

			_renderers.Buffer[i].Render(this);
			lastRendererHadRenderTarget = _renderers.Buffer[i].RenderTexture != null;
		}
	}

	/// <summary>
	/// After a render error stopped Render part way: clear the scene target so PostRender still presents a clean frame
	/// (the UI over the clear colour) instead of drawing the UI over the previous frame.
	/// </summary>
	internal void ClearAfterRenderError()
	{
		Core.GraphicsDevice.SetRenderTarget(_sceneRenderTarget);
		Core.GraphicsDevice.Clear(EffectiveClearColor);
	}

	/// <summary>
	/// any PostProcessors present get to do their processing then we do the final render of the RenderTarget to the screen.
	/// In almost all cases finalRenderTarget will be null. The only time it will have a value is the first frame of a
	/// SceneTransition if the transition is requesting the render.
	/// </summary>
	/// <returns>The render.</returns>
	internal void PostRender(RenderTarget2D finalRenderTarget = null)
	{
		var enabledCounter = 0;
		if (EnablePostProcessing)
			for (var i = 0; i < _postProcessors.Length; i++)
				if (_postProcessors.Buffer[i].Enabled)
				{
					var isEven = Mathf.IsEven(enabledCounter);
					enabledCounter++;

					var source = isEven ? _sceneRenderTarget : _destinationRenderTarget;
					var destination = !isEven ? _sceneRenderTarget : _destinationRenderTarget;
					_postProcessors.Buffer[i].Process(source, destination);
				}

		// deal with our Renderers that want to render after PostProcessors if we have any
		for (var i = 0; i < _afterPostProcessorRenderers.Length; i++)
		{
			if (i == 0)
			{
				// we need to set the proper RenderTarget here. We want the last one that was the destination of our PostProcessors
				var currentRenderTarget = Mathf.IsEven(enabledCounter) ? _sceneRenderTarget : _destinationRenderTarget;
				Core.GraphicsDevice.SetRenderTarget(currentRenderTarget);
			}

			// force a Camera matrix update to account for the new Viewport size
			if (_afterPostProcessorRenderers.Buffer[i].Camera != null)
				_afterPostProcessorRenderers.Buffer[i].Camera.ForceMatrixUpdate();
			_afterPostProcessorRenderers.Buffer[i].Render(this);
		}

		// if we have a screenshot request deal with it before the final render to the backbuffer
		if (_screenshotRequestCallback != null)
		{
			var tex = new Texture2D(Core.GraphicsDevice, _sceneRenderTarget.Width, _sceneRenderTarget.Height);
			var data = new int[tex.Bounds.Width * tex.Bounds.Height];

			var currentRenderTarget = Mathf.IsEven(enabledCounter) ? _sceneRenderTarget : _destinationRenderTarget;
			currentRenderTarget.GetData(data);
			tex.SetData(data);
			_screenshotRequestCallback(tex);

			_screenshotRequestCallback = null;
		}

		// render our final result to the backbuffer or let our delegate do so
		if (_finalRenderDelegate != null)
		{
			var currentRenderTarget = Mathf.IsEven(enabledCounter) ? _sceneRenderTarget : _destinationRenderTarget;
			_finalRenderDelegate.HandleFinalRender(finalRenderTarget, LetterboxColor, currentRenderTarget,
				_finalRenderDestinationRect, SamplerState);
		}
		else
		{
			var currentRenderTarget = Mathf.IsEven(enabledCounter) ? _sceneRenderTarget : _destinationRenderTarget;
			Core.GraphicsDevice.SetRenderTarget(finalRenderTarget);
			Core.GraphicsDevice.Clear(LetterboxColor);

			// Use PointClamp for the final blit: UV must not wrap at edges.
			// The scene's SamplerState (which may use Wrap addressing) is for in-scene
			// sprite rendering only, not for the fullscreen render-target-to-backbuffer blit.
			var blitSampler = SamplerState.Filter == TextureFilter.Linear
				? SamplerState.LinearClamp
				: SamplerState.PointClamp;
			Graphics.Instance.Batcher.Begin(BlendState.Opaque, blitSampler, null, null);
			Graphics.Instance.Batcher.Draw(currentRenderTarget, _finalRenderDestinationRect, Color.White);
			Graphics.Instance.Batcher.End();
		}
	}

	private void OnGraphicsDeviceReset()
	{
		UpdateResolutionScaler();
	}

	private void OnOrientationChanged()
	{
		UpdateResolutionScaler();
	}

	#endregion
	
	#region Resolution Policy

	/// <summary>
	/// sets the design size and resolution policy then updates the render textures
	/// </summary>
	/// <param name="width">Width.</param>
	/// <param name="height">Height.</param>
	/// <param name="sceneResolutionPolicy">Scene resolution policy.</param>
	/// <param name="horizontalBleed">Horizontal bleed size. Used only if resolution policy is set to <see cref="SceneResolutionPolicy.BestFit"/>.</param>
	/// <param name="verticalBleed">Vertical bleed size. Used only if resolution policy is set to <see cref="SceneResolutionPolicy.BestFit"/>.</param>
	public void SetDesignResolution(int width, int height, SceneResolutionPolicy sceneResolutionPolicy,
		int horizontalBleed = 0, int verticalBleed = 0)
	{
		_designResolutionSize = new Point(width, height);
		_resolutionPolicy = sceneResolutionPolicy;
		if (_resolutionPolicy == SceneResolutionPolicy.BestFit)
			_designBleedSize = new Point(horizontalBleed, verticalBleed);
		UpdateResolutionScaler();
	}


	/// <summary>
	/// sets the default design size and resolution policy that new scenes will use. horizontal/verticalBleed are only relevant for BestFit.
	/// </summary>
	/// <param name="width">Width.</param>
	/// <param name="height">Height.</param>
	/// <param name="sceneResolutionPolicy">Scene resolution policy.</param>
	/// <param name="horizontalBleed">Horizontal bleed size. Used only if resolution policy is set to <see cref="SceneResolutionPolicy.BestFit"/>.</param>
	/// <param name="verticalBleed">Vertical bleed size. Used only if resolution policy is set to <see cref="SceneResolutionPolicy.BestFit"/>.</param>
	public static void SetDefaultDesignResolution(int width, int height,
		SceneResolutionPolicy sceneResolutionPolicy,
		int horizontalBleed = 0, int verticalBleed = 0)
	{
		_defaultDesignResolutionSize = new Point(width, height);
		_defaultSceneResolutionPolicy = sceneResolutionPolicy;
		if (_defaultSceneResolutionPolicy == SceneResolutionPolicy.BestFit)
			_defaultDesignBleedSize = new Point(horizontalBleed, verticalBleed);
	}

	private void UpdateResolutionScaler()
	{
		var designSize = _designResolutionSize;
		var screenSize = UsesSmoothPixelArt && _pixelArtViewportSize.HasValue
			? _pixelArtViewportSize.Value : new Point(Screen.Width, Screen.Height);
		var screenAspectRatio = (float)screenSize.X / (float)screenSize.Y;

		var renderTargetWidth = screenSize.X;
		var renderTargetHeight = screenSize.Y;

		var resolutionScaleX = (float)screenSize.X / (float)designSize.X;
		var resolutionScaleY = (float)screenSize.Y / (float)designSize.Y;

		var rectCalculated = false;

		// calculate the scale used by the PixelPerfect variants
		PixelPerfectScale = 1;
		PixelArtRenderScale = 1;
		if (_resolutionPolicy != SceneResolutionPolicy.None)
		{
			if ((float)designSize.X / (float)designSize.Y > screenAspectRatio)
				PixelPerfectScale = screenSize.X / designSize.X;
			else
				PixelPerfectScale = screenSize.Y / designSize.Y;

			if (PixelPerfectScale == 0)
				PixelPerfectScale = 1;
		}

		switch (UsesSmoothPixelArt ? SceneResolutionPolicy.SmoothPixelPerfect : _resolutionPolicy)
		{
			case SceneResolutionPolicy.None:
				_finalRenderDestinationRect.X = _finalRenderDestinationRect.Y = 0;
				_finalRenderDestinationRect.Width = screenSize.X;
				_finalRenderDestinationRect.Height = screenSize.Y;
				rectCalculated = true;
				break;
			case SceneResolutionPolicy.ExactFit:
				// exact design size render texture
				renderTargetWidth = designSize.X;
				renderTargetHeight = designSize.Y;
				break;
			case SceneResolutionPolicy.NoBorder:
				// exact design size render texture
				renderTargetWidth = designSize.X;
				renderTargetHeight = designSize.Y;

				resolutionScaleX = resolutionScaleY = Math.Max(resolutionScaleX, resolutionScaleY);
				break;
			case SceneResolutionPolicy.NoBorderPixelPerfect:
				// exact design size render texture
				renderTargetWidth = designSize.X;
				renderTargetHeight = designSize.Y;

				// we are going to do some cropping so we need to use floats for the scale then round up
				PixelPerfectScale = 1;
				if ((float)designSize.X / (float)designSize.Y < screenAspectRatio)
				{
					var floatScale = (float)screenSize.X / (float)designSize.X;
					PixelPerfectScale = Mathf.CeilToInt(floatScale);
				}
				else
				{
					var floatScale = (float)screenSize.Y / (float)designSize.Y;
					PixelPerfectScale = Mathf.CeilToInt(floatScale);
				}

				if (PixelPerfectScale == 0)
					PixelPerfectScale = 1;

				_finalRenderDestinationRect.Width = Mathf.CeilToInt(designSize.X * PixelPerfectScale);
				_finalRenderDestinationRect.Height = Mathf.CeilToInt(designSize.Y * PixelPerfectScale);
				_finalRenderDestinationRect.X = (screenSize.X - _finalRenderDestinationRect.Width) / 2;
				_finalRenderDestinationRect.Y = (screenSize.Y - _finalRenderDestinationRect.Height) / 2;
				rectCalculated = true;

				break;
			case SceneResolutionPolicy.ShowAll:
				resolutionScaleX = resolutionScaleY = Math.Min(resolutionScaleX, resolutionScaleY);

				renderTargetWidth = designSize.X;
				renderTargetHeight = designSize.Y;
				break;
			case SceneResolutionPolicy.SmoothPixelPerfect:
				bool fixedFrame = Project.ProjectSettings.Instance?.Rendering?.SmoothPixelArtFixedFrame == true;
				float frameScale = Math.Min(resolutionScaleX, resolutionScaleY);
				PixelPerfectScale = Math.Max(1, (int)(fixedFrame ? Math.Ceiling(frameScale) : Math.Floor(frameScale + 0.5f)));
				PixelArtRenderScale = PixelPerfectScale;
				// Every screen-sized buffer grows with the square of this scale (36 times the art at 4K). Above the
				// cap the scene renders at a whole divisor of the display scale and the final blit doubles or
				// triples it, which stays pixel-exact. A scale with no such divisor is left alone.
				int maxScale = Project.ProjectSettings.Instance?.Rendering?.SmoothPixelArtMaxScale ?? 0;
				if (fixedFrame && maxScale > 0 && PixelPerfectScale > maxScale)
					for (int divisor = maxScale; divisor > 1; divisor--)
						if (PixelPerfectScale % divisor == 0) { PixelArtRenderScale = divisor; break; }
				renderTargetWidth = fixedFrame ? designSize.X * PixelArtRenderScale : screenSize.X;
				renderTargetHeight = fixedFrame ? designSize.Y * PixelArtRenderScale : screenSize.Y;
				int displayWidth = fixedFrame ? Math.Max(1, (int)Math.Round(designSize.X * frameScale)) : renderTargetWidth;
				int displayHeight = fixedFrame ? Math.Max(1, (int)Math.Round(designSize.Y * frameScale)) : renderTargetHeight;
				_finalRenderDestinationRect = new Rectangle((screenSize.X - displayWidth) / 2,
					(screenSize.Y - displayHeight) / 2, displayWidth, displayHeight);
				rectCalculated = true;
				break;
			case SceneResolutionPolicy.ShowAllPixelPerfect:
				// exact design size render texture
				renderTargetWidth = designSize.X;
				renderTargetHeight = designSize.Y;

				_finalRenderDestinationRect.Width = Mathf.CeilToInt(designSize.X * PixelPerfectScale);
				_finalRenderDestinationRect.Height = Mathf.CeilToInt(designSize.Y * PixelPerfectScale);
				_finalRenderDestinationRect.X = (screenSize.X - _finalRenderDestinationRect.Width) / 2;
				_finalRenderDestinationRect.Y = (screenSize.Y - _finalRenderDestinationRect.Height) / 2;
				rectCalculated = true;

				break;
			case SceneResolutionPolicy.FixedHeight:
				resolutionScaleX = resolutionScaleY;
				designSize.X = Mathf.CeilToInt(screenSize.X / resolutionScaleX);

				// exact design size render texture for height but not width
				renderTargetWidth = designSize.X;
				renderTargetHeight = designSize.Y;
				break;
			case SceneResolutionPolicy.FixedHeightPixelPerfect:
				// start with exact design size render texture height. the width may change
				renderTargetHeight = designSize.Y;

				_finalRenderDestinationRect.Width = Mathf.CeilToInt(designSize.X * resolutionScaleX);
				_finalRenderDestinationRect.Height = Mathf.CeilToInt(designSize.Y * PixelPerfectScale);
				_finalRenderDestinationRect.X = (screenSize.X - _finalRenderDestinationRect.Width) / 2;
				_finalRenderDestinationRect.Y = (screenSize.Y - _finalRenderDestinationRect.Height) / 2;
				rectCalculated = true;

				renderTargetWidth = (int)(designSize.X * resolutionScaleX / PixelPerfectScale);
				break;
			case SceneResolutionPolicy.FixedWidth:
				resolutionScaleY = resolutionScaleX;
				designSize.Y = Mathf.CeilToInt(screenSize.Y / resolutionScaleY);

				// exact design size render texture for width but not height
				renderTargetWidth = designSize.X;
				renderTargetHeight = designSize.Y;
				break;
			case SceneResolutionPolicy.FixedWidthPixelPerfect:
				// start with exact design size render texture width. the height may change
				renderTargetWidth = designSize.X;

				_finalRenderDestinationRect.Width = Mathf.CeilToInt(designSize.X * PixelPerfectScale);
				_finalRenderDestinationRect.Height = Mathf.CeilToInt(designSize.Y * resolutionScaleY);
				_finalRenderDestinationRect.X = (screenSize.X - _finalRenderDestinationRect.Width) / 2;
				_finalRenderDestinationRect.Y = (screenSize.Y - _finalRenderDestinationRect.Height) / 2;
				rectCalculated = true;

				renderTargetHeight = (int)(designSize.Y * resolutionScaleY / PixelPerfectScale);

				break;
			case SceneResolutionPolicy.BestFit:
				var safeScaleX = (float)screenSize.X / (designSize.X - _designBleedSize.X);
				var safeScaleY = (float)screenSize.Y / (designSize.Y - _designBleedSize.Y);

				var resolutionScale = MathHelper.Max(resolutionScaleX, safeScaleX);
				var safeScale = MathHelper.Min(safeScaleX, safeScaleY);

				resolutionScaleX = resolutionScaleY = MathHelper.Min(resolutionScale, safeScale);

				renderTargetWidth = designSize.X;
				renderTargetHeight = designSize.Y;

				break;
		}

		// if we didnt already calculate a rect (None and all pixel perfect variants calculate it themselves) calculate it now
		if (!rectCalculated)
		{
			// calculate the display rect of the RenderTarget
			var renderWidth = designSize.X * resolutionScaleX;
			var renderHeight = designSize.Y * resolutionScaleY;

			_finalRenderDestinationRect = RectangleExt.FromFloats((screenSize.X - renderWidth) / 2,
				(screenSize.Y - renderHeight) / 2, renderWidth, renderHeight);
		}


		// set some values in the Input class to translate mouse position to our scaled resolution
		var scaleX = renderTargetWidth / (float)_finalRenderDestinationRect.Width;
		var scaleY = renderTargetHeight / (float)_finalRenderDestinationRect.Height;

		Input._resolutionScale = new Vector2(scaleX, scaleY);
		Input._resolutionOffset = _finalRenderDestinationRect.Location;

		// resize our RenderTargets
		if (_sceneRenderTarget != null)
			_sceneRenderTarget.Dispose();
		_sceneRenderTarget = RenderTarget.Create(renderTargetWidth, renderTargetHeight);

		// only create the destinationRenderTarget if it already exists, which would indicate we have PostProcessors
		if (_destinationRenderTarget != null)
		{
			_destinationRenderTarget.Dispose();
			_destinationRenderTarget = RenderTarget.Create(renderTargetWidth, renderTargetHeight);
		}

		// notify the Renderers, PostProcessors and FinalRenderDelegate of the change in render texture size
		for (var i = 0; i < _renderers.Length; i++)
			_renderers.Buffer[i].OnSceneBackBufferSizeChanged(renderTargetWidth, renderTargetHeight);

		for (var i = 0; i < _afterPostProcessorRenderers.Length; i++)
			_afterPostProcessorRenderers.Buffer[i]
				.OnSceneBackBufferSizeChanged(renderTargetWidth, renderTargetHeight);

		for (var i = 0; i < _postProcessors.Length; i++)
			_postProcessors.Buffer[i].OnSceneBackBufferSizeChanged(renderTargetWidth, renderTargetHeight);

		if (_finalRenderDelegate != null)
			_finalRenderDelegate.OnSceneBackBufferSizeChanged(renderTargetWidth, renderTargetHeight);
		
		Camera?.ForceMatrixUpdate();
		//TODO: Fix this working against the camera being assigned a position when we begin the scene
		//Camera.OnSceneRenderTargetSizeChanged(renderTargetWidth, renderTargetHeight);
	}

	#endregion
	
	#region Utils

	/// <summary>
	/// after the next draw completes this will clone the backbuffer and call callback with the clone. Note that you must dispose of the
	/// Texture2D when done with it!
	/// </summary>
	/// <param name="callback">Callback.</param>
	public void RequestScreenshot(Action<Texture2D> callback)
	{
		_screenshotRequestCallback = callback;
	}

	#endregion

	#region SceneComponent Management

	/// <summary>
	/// Adds and returns a SceneComponent to the components list
	/// </summary>
	/// <returns>Scene.</returns>
	/// <typeparam name="T">The 1st type parameter.</typeparam>
	public T AddSceneComponent<T>() where T : SceneComponent, new()
	{
		return AddSceneComponent(new T());
	}

	/// <summary>
	/// Adds and returns a SceneComponent to the components list
	/// </summary>
	/// <returns>Scene.</returns>
	/// <typeparam name="T">The 1st type parameter.</typeparam>
	public T AddSceneComponent<T>(T component) where T : SceneComponent
	{
		component.Scene = this;

		// During scene load (_didSceneBegin is false), defer OnEnabled and OnStart so they
		// fire after data is applied and references are resolved. EntityList.UpdateLists()
		// handles the deferred calls for all scene-load components on the first Update().
		//
		// At runtime (_didSceneBegin is true), call both immediately — data has already been
		// applied by the caller and there is no pending entity-addition flush to piggyback on.
		if (_didSceneBegin)
		{
			component.OnEnabled();
		}

		_sceneComponents.Add(component);
		_sceneComponents.Sort();

		if (_didSceneBegin && !component._onStartCalled)
		{
			component.OnStart();
			component._onStartCalled = true;
		}

		return component;
	}

	/// <summary>
	/// Gets the first SceneComponent of type T and returns it. If no component is found returns null.
	/// </summary>
	/// <returns>The component.</returns>
	/// <typeparam name="T">The 1st type parameter.</typeparam>
	public T GetSceneComponent<T>() where T : SceneComponent
	{
		for (var i = 0; i < _sceneComponents.Length; i++)
		{
			var component = _sceneComponents.Buffer[i];
			if (component is T)
				return component as T;
		}

		return null;
	}

	/// <summary>
	/// Gets the first SceneComponent of type T and returns it. If no SceneComponent is found the SceneComponent will be created.
	/// </summary>
	/// <returns>The component.</returns>
	/// <typeparam name="T">The 1st type parameter.</typeparam>
	public T GetOrCreateSceneComponent<T>() where T : SceneComponent, new()
	{
		var comp = GetSceneComponent<T>();
		if (comp == null)
			comp = AddSceneComponent<T>();

		return comp;
	}

	/// <summary>
	/// removes the first SceneComponent of type T from the components list
	/// </summary>
	/// <returns><c>true</c>, if component was removed, <c>false</c> otherwise.</returns>
	/// <typeparam name="T">The 1st type parameter.</typeparam>
	public bool RemoveSceneComponent<T>() where T : SceneComponent
	{
		var comp = GetSceneComponent<T>();
		if (comp != null)
		{
			RemoveSceneComponent(comp);
			return true;
		}

		return false;
	}

	/// <summary>
	/// removes a SceneComponent from the SceneComponents list
	/// </summary>
	public void RemoveSceneComponent(SceneComponent component)
	{
		Insist.IsTrue(_sceneComponents.Contains(component), "SceneComponent {0} is not in the SceneComponents list!",
			component);
		_sceneComponents.Remove(component);
		component.OnRemovedFromScene();
	}

	#endregion

	#region Renderer/PostProcessor Management

	/// <summary>
	/// adds a Renderer to the scene
	/// </summary>
	/// <returns>The renderer.</returns>
	/// <param name="renderer">Renderer.</param>
	public T AddRenderer<T>(T renderer) where T : Renderer
	{
		renderer.Scene = this;
		if (renderer.WantsToRenderAfterPostProcessors)
		{
			_afterPostProcessorRenderers.Add(renderer);
			_afterPostProcessorRenderers.Sort();
		}
		else
		{
			_renderers.Add(renderer);
			_renderers.Sort();
		}

		renderer.OnAddedToScene(this);

		// if we already began let the PostProcessor know what size our RenderTarget is
		if (_didSceneBegin)
			renderer.OnSceneBackBufferSizeChanged(_sceneRenderTarget.Width, _sceneRenderTarget.Height);

		return renderer;
	}

	/// <summary>
	/// gets the first Renderer of Type T
	/// </summary>
	/// <returns>The renderer.</returns>
	public T GetRenderer<T>() where T : Renderer
	{
		for (var i = 0; i < _renderers.Length; i++)
			if (_renderers.Buffer[i] is T)
				return _renderers[i] as T;

		for (var i = 0; i < _afterPostProcessorRenderers.Length; i++)
			if (_afterPostProcessorRenderers.Buffer[i] is T)
				return _afterPostProcessorRenderers.Buffer[i] as T;

		return null;
	}

	/// <summary>
	/// removes the Renderer from the scene
	/// </summary>
	/// <param name="renderer">Renderer.</param>
	public void RemoveRenderer(Renderer renderer)
	{
		Insist.IsTrue(_renderers.Contains(renderer) || _afterPostProcessorRenderers.Contains(renderer));

		if (renderer.WantsToRenderAfterPostProcessors)
			_afterPostProcessorRenderers.Remove(renderer);
		else
			_renderers.Remove(renderer);
		renderer.Unload();
		renderer.Scene = null;
	}

	/// <summary>
	/// adds a PostProcessor to the scene. Sets the scene field and calls PostProcessor.onAddedToScene so that PostProcessors can load
	/// resources using the scenes ContentManager.
	/// </summary>
	/// <param name="postProcessor">Post processor.</param>
	public T AddPostProcessor<T>(T postProcessor) where T : PostProcessor
	{
		_postProcessors.Add(postProcessor);
		_postProcessors.Sort();
		postProcessor.OnAddedToScene(this);

		// if we already began let the PostProcessor know what size our RenderTarget is
		if (_didSceneBegin)
			postProcessor.OnSceneBackBufferSizeChanged(_sceneRenderTarget.Width, _sceneRenderTarget.Height);

		// lazily create the 2nd RenderTarget for post processing only when a PostProcessor is added
		if (_destinationRenderTarget == null)
		{
			if (_sceneRenderTarget != null)
				_destinationRenderTarget = RenderTarget.Create(_sceneRenderTarget.Width, _sceneRenderTarget.Height);
			else
				_destinationRenderTarget = RenderTarget.Create();
		}

		return postProcessor;
	}

	/// <summary>
	/// gets the first PostProcessor of Type T
	/// </summary>
	/// <returns>The post processor.</returns>
	/// <typeparam name="T">The 1st type parameter.</typeparam>
	public T GetPostProcessor<T>() where T : PostProcessor
	{
		for (var i = 0; i < _postProcessors.Length; i++)
			if (_postProcessors.Buffer[i] is T)
				return _postProcessors[i] as T;

		return null;
	}

	/// <summary>
	/// removes a PostProcessor. Note that unload is not called when removing so if you no longer need the PostProcessor be sure to call
	/// unload to free resources.
	/// </summary>
	/// <param name="postProcessor">Step.</param>
	public void RemovePostProcessor(PostProcessor postProcessor)
	{
		Insist.IsTrue(_postProcessors.Contains(postProcessor));

		_postProcessors.Remove(postProcessor);
		postProcessor.Unload();
	}

	#endregion
}
