using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Voltage.Materials;
using System;
using System.Collections.Generic;
using System.Linq;
using Voltage.DeferredLighting;
using Voltage.Textures;
using Voltage.Utils;

namespace Voltage.Sprites;

public class AnimationEvent
{
    public int StartFrame;
    public string Name;
    public Action Callback;
    public string AnimationName;
    public string EventType;

    public AnimationEvent() { }

    public AnimationEvent(int frame, string name, Action callback, string animationName = null)
    {
        StartFrame = frame;
        Name = name;
        Callback = callback;
        AnimationName = animationName;
        EventType = "DefaultEvent";
    }
}

public class LongAnimationEvent : AnimationEvent
{
	public int EndFrame;

	public LongAnimationEvent() { }

	public LongAnimationEvent(int frameStart, int frameEnd, string name, Action callback, string animationName = null)
	{
		StartFrame = frameStart;
		EndFrame = frameEnd;
		Name = name;
		Callback = callback;
		AnimationName = animationName;
		EventType = "LongEvent";
	}
}

/// <summary>
/// SpriteAnimator handles the display and animation of a sprite
/// </summary>
public partial class SpriteAnimator : SpriteRenderer, IUpdatable
{
	/// <summary>
	/// Serializable data for SpriteAnimator component.
	/// </summary>
	public class SpriteAnimatorComponentData : ComponentData
	{
		public string CurrentAnimationName = "";
		public bool IsPlaying = false;
		public float Speed = 1.0f;
		public SpriteAnimator.LoopMode CurrentLoopMode = SpriteAnimator.LoopMode.Loop;
		public int CurrentFrame = 0;
		public float ElapsedTime = 0f;
		public string TextureFilePath = "";
		public Voltage.Serialization.AssetReference AsepriteAsset;
		public byte ColorR = 255;
		public byte ColorG = 255;
		public byte ColorB = 255;
		public byte ColorA = 255;
		public Vector2 LocalOffset = Vector2.Zero;
		public Vector2 Origin = Vector2.Zero;
		public float RotationOffset = 0f;
		public float LayerDepth = 0f;
		public int RenderLayer = 0;
		public SpriteEffects SpriteEffects = SpriteEffects.None;
		public List<string> LoadedLayers = new();
		public string LoadedTag = "";

		// Animation events
		public List<AnimationEvent> AnimationEvents = new();

		// Helper property to get/set Color easily (not serialized)
		public Color Color
		{
			get => new Color(ColorR, ColorG, ColorB, ColorA);
			set
			{
				ColorR = value.R;
				ColorG = value.G;
				ColorB = value.B;
				ColorA = value.A;
			}
		}

		public SpriteAnimatorComponentData()
		{
			// Initialize with default values
			CurrentAnimationName = "";
			IsPlaying = false;
			Speed = 1.0f;
			CurrentLoopMode = SpriteAnimator.LoopMode.Loop;
			CurrentFrame = 0;
			ElapsedTime = 0f;

			// SpriteRenderer defaults
			TextureFilePath = "";
			ColorR = 255;
			ColorG = 255;
			ColorB = 255;
			ColorA = 255;
			LocalOffset = Vector2.Zero;
			Origin = Vector2.Zero;
			LayerDepth = 0f;
			RenderLayer = 0;
			Enabled = true;
			SpriteEffects = SpriteEffects.None;

			AnimationEvents = new List<AnimationEvent>();
		}

		public SpriteAnimatorComponentData(SpriteAnimator animator)
		{
			// Capture current animation state
			CurrentAnimationName = animator.CurrentAnimationName ?? "";
			IsPlaying = animator.IsRunning;
			Speed = animator.Speed;
			CurrentLoopMode = animator.CurrentLoopMode;
			CurrentFrame = animator.CurrentFrame;
			ElapsedTime = animator.CurrentElapsedTime;

			// Capture SpriteRenderer properties using the Color helper property
			TextureFilePath = animator.TextureFilePath ?? "";
			AsepriteAsset = animator.AsepriteAsset;
			Color = animator.Color;  // This uses the helper property to set RGBA components
			LocalOffset = animator.LocalOffset;
			Origin = animator.Origin;
			RotationOffset = animator.RotationOffset;
			LayerDepth = animator.LayerDepth;
			RenderLayer = animator.RenderLayer;
			Enabled = animator.Enabled;
			SpriteEffects = animator.SpriteEffects;

			// Copy animation events
			AnimationEvents = animator.AnimationEvents != null
				? new List<AnimationEvent>(animator.AnimationEvents)
				: new List<AnimationEvent>();

			LoadedLayers = animator.LoadedLayers != null ? new List<string>(animator.LoadedLayers) : new List<string>();
			LoadedTag = animator.LoadedTag ?? "";
		}
	}

	private SpriteAnimatorComponentData _animatorData = new SpriteAnimatorComponentData();

	/// <summary>
	/// List of animation events for this animator.
	/// </summary>
	public List<AnimationEvent> AnimationEvents { get; set; } = new();
	private Dictionary<(string animationName, string eventName), List<Action>> _animationEventSubscribers = new();
	public string TextureFilePath { get; set; } = "";
	[Voltage.Serialization.AssetType(".aseprite", ".ase")]
	public Voltage.Serialization.AssetReference AsepriteAsset; // GUID-based reference

	public List<string> LoadedLayers { get; set; } = new();
	public string LoadedTag { get; set; } = "";

	public override ComponentData Data
	{
		get
		{
			// Always ensure _animatorData exists
			if (_animatorData == null)
				_animatorData = new SpriteAnimatorComponentData();

			// Update current animation state
			_animatorData.CurrentAnimationName = CurrentAnimationName ?? "";
			_animatorData.IsPlaying = IsRunning;
			_animatorData.Speed = Speed;
			_animatorData.CurrentLoopMode = CurrentLoopMode;
			_animatorData.CurrentFrame = CurrentFrame;
			_animatorData.ElapsedTime = CurrentElapsedTime;

			// Update SpriteRenderer properties
			_animatorData.Color = Color;
			_animatorData.LocalOffset = LocalOffset;
			_animatorData.Origin = Origin;
			_animatorData.RotationOffset = RotationOffset;
			_animatorData.LayerDepth = LayerDepth;
			_animatorData.RenderLayer = RenderLayer;
			_animatorData.Enabled = Enabled;
			_animatorData.SpriteEffects = SpriteEffects;

			// Update TextureFilePath for animator
			_animatorData.TextureFilePath = TextureFilePath;
				_animatorData.AsepriteAsset = AsepriteAsset;

			// Update animation events
			_animatorData.AnimationEvents = AnimationEvents != null
				? new List<AnimationEvent>(AnimationEvents)
				: new List<AnimationEvent>();

			_animatorData.LoadedLayers = LoadedLayers != null ? new List<string>(LoadedLayers) : new List<string>();
			_animatorData.LoadedTag = LoadedTag ?? "";

			return _animatorData;
		}
		set
		{
			if (value is SpriteAnimatorComponentData animatorData)
			{
				// Store the data first
				_animatorData = animatorData;

				// Apply SpriteRenderer properties
				Color = animatorData.Color;
				LocalOffset = animatorData.LocalOffset;
				Origin = animatorData.Origin;
				RotationOffset = animatorData.RotationOffset;
				LayerDepth = animatorData.LayerDepth;
				RenderLayer = animatorData.RenderLayer;
				Enabled = animatorData.Enabled;
				SpriteEffects = animatorData.SpriteEffects;

				// Apply animation properties
				Speed = animatorData.Speed;

				// Apply animation events
				AnimationEvents = animatorData.AnimationEvents != null
					? new List<AnimationEvent>(animatorData.AnimationEvents)
					: new List<AnimationEvent>();

				// Apply TextureFilePath
				TextureFilePath = animatorData.TextureFilePath ?? "";
				AsepriteAsset = animatorData.AsepriteAsset;

				LoadedLayers = animatorData.LoadedLayers != null ? new List<string>(animatorData.LoadedLayers) : new List<string>();
				LoadedTag = animatorData.LoadedTag ?? "";
			}
		}
	}

	public enum LoopMode
	{
		/// <summary>
		/// Play the sequence in a loop forever [A][B][C][A][B][C][A][B][C]...
		/// </summary>
		Loop,

		/// <summary>
		/// Play the sequence once [A][B][C] then pause and set time to 0 [A]
		/// </summary>
		Once,

		/// <summary>
		/// Plays back the animation once, [A][B][C]. When it reaches the end, it will keep playing the last frame and never stop playing
		/// </summary>
		ClampForever,

		/// <summary>
		/// Play the sequence in a ping pong loop forever [A][B][C][B][A][B][C][B]...
		/// </summary>
		PingPong,

		/// <summary>
		/// Play the sequence once forward then back to the start [A][B][C][B][A] then pause and set time to 0
		/// </summary>
		PingPongOnce
	}

	public enum State
	{
		None,
		Running,
		Paused,
		Completed
	}

	public enum PingPongLoopStates
	{
		Ping,
		Pong
	}

	/// <summary>
	/// fired when an animation completes, includes the animation name;
	/// </summary>
	public event Action<string> OnAnimationCompletedEvent;

	/// <summary>
	/// animation playback speed
	/// </summary>
	[Range(-10f, 10f)]
	public float Speed = 1;

	/// <summary>
	/// the current state of the animation
	/// </summary>
	public State AnimationState { get; private set; } = State.None;

	/// <summary>
	/// the current animation
	/// </summary>
	public SpriteAnimation CurrentAnimation { get; private set; }

	/// <summary>
	/// the name of the current animation
	/// </summary>
	public string CurrentAnimationName { get; private set; }

	/// <summary>
	/// index of the current frame in sprite array of the current animation
	/// </summary>
	public int CurrentFrame { get; set; }

	/// <summary>
	/// amount of frames in the current animation
	/// </summary>
	public int FrameCount { get; private set; }

	/// <summary>
	/// returns the total elapsed time of the animation.
	/// </summary>
	public float CurrentElapsedTime { get; private set; }

	/// <summary>
	/// Provides access to list of available animations
	/// </summary>
	public Dictionary<string, SpriteAnimation> Animations { get; private set; }
		= new();

	/// <summary>
	/// Mode of looping the animation.
	/// It can have 5 different values: Loop, Once, ClampForever, PingPong and PingPongOnce. Defaults to Loop.
	/// </summary>
	public LoopMode CurrentLoopMode { get; private set; }

	/// <summary>
	/// The amount of seconds remaining in the current frame
	/// </summary>
	public float FrameTimeLeft { get; private set; }


	public PingPongLoopStates PingPongLoopState { get; set; }

	private bool _pingPongOnceAnimationStarted = false;

	public SpriteAnimator()
	{
	}

	public SpriteAnimator(Sprite sprite)
	{
		SetSprite(sprite);
	}

#if EDITOR // Pause/UnPause animations in Play Mode
	public override void OnEnabled()
	{
		if (Core.IsEditMode)
			Pause();
		else
			UnPause();

		Core.OnSwitchEditMode -= PauseInEditMode;
		Core.OnSwitchEditMode += PauseInEditMode;
	}

	private void PauseInEditMode(bool isEditMode)
	{
		if (isEditMode && AnimationState == State.Running)
			Pause();
		else if(!isEditMode && AnimationState != State.Running)
			UnPause();
	}

	public override void OnDisabled()
	{
		Core.OnSwitchEditMode -= PauseInEditMode;
	}

	// A removed component or a torn-down scene never gets OnDisabled, and the static event would keep
	// the animator, its entity and its scene alive after every Play.
	public override void OnRemovedFromEntity()
	{
		Core.OnSwitchEditMode -= PauseInEditMode;
		base.OnRemovedFromEntity();
	}
#endif

	public virtual void Update()
	{
		if (AnimationState != State.Running || CurrentAnimation == null)
			return;

		CurrentElapsedTime += Time.DeltaTime;
		FrameTimeLeft -= Time.DeltaTime;

		// Execute LongAnimationEvent every tick if in range
		foreach (var evt in AnimationEvents)
		{
			if (evt is LongAnimationEvent longEvt)
			{
				if ((string.IsNullOrEmpty(longEvt.AnimationName) || longEvt.AnimationName == CurrentAnimationName) &&
				    CurrentFrame >= longEvt.StartFrame && CurrentFrame <= longEvt.EndFrame && !string.IsNullOrEmpty(longEvt.Name))
				{
					var key = (CurrentAnimationName, longEvt.Name);
					if (_animationEventSubscribers.TryGetValue(key, out var subscribers))
					{
						foreach (var subscriber in subscribers)
							subscriber?.Invoke();
					}
					longEvt.Callback?.Invoke();
				}
			}
		}

		// Fire normal AnimationEvents when the frame ENDS (before changing frame)
		if (ShouldChangeFrame())
		{
			foreach (var evt in AnimationEvents)
			{
				if (evt is LongAnimationEvent)
					continue; // Skip, handled above

				if ((string.IsNullOrEmpty(evt.AnimationName) || evt.AnimationName == CurrentAnimationName) &&
				    evt.StartFrame == CurrentFrame && !string.IsNullOrEmpty(evt.Name))
				{
					var key = (CurrentAnimationName, evt.Name);
					if (_animationEventSubscribers.TryGetValue(key, out var subscribers))
					{
						foreach (var subscriber in subscribers)
							subscriber?.Invoke();
					}
					evt.Callback?.Invoke();
				}
			}
			NextFrame();
		}
	}

	/// <summary>
	/// Resolves the Aseprite file to load, GUID-first so it survives a rename/move, falling back to the
	/// stored path. Backfills the GUID for scenes saved before the animator tracked one, re-derives it when
	/// the path was pointed at a different asset (e.g. via the inspector), and keeps the stored path in sync.
	/// </summary>
	private string ResolveAsepriteLoadPath()
	{
		// The path was changed externally to a different asset than the tracked reference — re-derive it.
		var diverged = AsepriteAsset.IsValid && !string.IsNullOrEmpty(TextureFilePath) &&
		               !PathsEqual(AsepriteAsset.AssetPath, TextureFilePath);

		if ((!AsepriteAsset.IsValid || diverged) && !string.IsNullOrEmpty(TextureFilePath) &&
		    Scene.AssetReferenceResolver != null)
			AsepriteAsset = Scene.AssetReferenceResolver(TextureFilePath);

		if (AsepriteAsset.IsValid)
		{
			var absolute = AsepriteAsset.ResolvePath();
			if (!string.IsNullOrEmpty(absolute))
			{
				// Refresh the stored path so a rename/move shows up in the inspector and the fallback.
				var refreshed = Scene.AssetReferenceResolver?.Invoke(absolute) ?? default;
				if (refreshed.IsValid && !string.IsNullOrEmpty(refreshed.AssetPath))
				{
					AsepriteAsset.AssetPath = refreshed.AssetPath;
					TextureFilePath = refreshed.AssetPath;
				}
				return absolute;
			}
		}

		return TextureFilePath;
	}

	private static bool PathsEqual(string a, string b)
	{
		if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
			return string.IsNullOrEmpty(a) && string.IsNullOrEmpty(b);
		return string.Equals(a.Replace('\\', '/'), b.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Loads EVERY Aseprite tag from <see cref="TextureFilePath"/> as its own named animation (keyed by tag
	/// name). A tag-less file becomes a single "Default" animation over all frames. Returns the number loaded.
	/// </summary>
	public int LoadAllAnimations()
	{
		var path = ResolveAsepriteLoadPath();
		if (string.IsNullOrEmpty(path))
			return 0;

		var content = Entity?.Scene?.Content ?? Core.Content;
		var atlas = content.LoadAsepriteAtlas(path, LoadedLayers, out var firstFrameRate);

		if (atlas.AnimationNames is { Length: > 0 })
		{
			var spriteCopies = new Dictionary<Sprite, Sprite>();
			foreach (var name in atlas.AnimationNames)
			{
				if (!Animations.ContainsKey(name))
				{
					var source = atlas.GetAnimation(name);
					var sprites = new Sprite[source.Sprites.Length];
					for (var i = 0; i < sprites.Length; i++)
					{
						var shared = source.Sprites[i];
						if (!spriteCopies.TryGetValue(shared, out var sprite))
						{
							sprite = shared.Clone();
							spriteCopies.Add(shared, sprite);
						}
						sprites[i] = sprite;
					}
					AddAnimation(name, new SpriteAnimation(sprites, (float[])source.FrameRates.Clone()));
				}
			}

			return atlas.AnimationNames.Length;
		}

		// No tags: expose the whole timeline as one "Default" animation.
		if (atlas.Sprites is { Length: > 0 })
		{
			AddAnimation("Default", atlas.Sprites.Select(sprite => sprite.Clone()).ToArray(), firstFrameRate);
			return 1;
		}

		return 0;
	}

	/// <summary>
	/// Loads every animation, then plays the serialized default (<see cref="LoadedTag"/>) — or the first
	/// animation if none is set. This is what makes the chosen animation resume on the next scene load.
	/// </summary>
	public override void OnStart()
	{
		base.OnStart();

		if (LoadAllAnimations() == 0)
			return;

		var toPlay = !string.IsNullOrEmpty(LoadedTag) && Animations.ContainsKey(LoadedTag)
			? LoadedTag
			: Animations.Keys.FirstOrDefault();

		if (toPlay != null)
			Play(toPlay);

#if EDITOR
		// OnEnabled pauses us for edit mode, but Play() above just set the state back to Running. Restore the
		// pause so animations stay frozen on their first frame in Edit/Pause mode (they resume on entering play).
		if (Core.IsEditMode)
			Pause();
#endif
	}

	public virtual void NextFrame()
	{
		switch (CurrentLoopMode)
		{
			case LoopMode.Loop:
				SetFrame((CurrentFrame + 1) % FrameCount);
				break;

			case LoopMode.Once:
			case LoopMode.ClampForever:
				var newFrame = CurrentFrame + 1;
				{
					if (newFrame >= FrameCount)
					{
						SetCompleted(CurrentLoopMode == LoopMode.Once);
					}
					else
					{
						SetFrame(newFrame);
					}
				}
				break;

			case LoopMode.PingPong:
				if (FrameCount == 1)
				{
					break;
				}

				ParsePingPongLoop();
				break;
			case LoopMode.PingPongOnce:
				if (CurrentFrame == 0)
				{
					if (_pingPongOnceAnimationStarted)
					{
						SetCompleted(true);
						break;
					}

					_pingPongOnceAnimationStarted = true;
				}

				ParsePingPongLoop();
				break;
		}
	}


	/// <summary>
	/// adds all the animations from the SpriteAtlas
	/// </summary>
	public SpriteAnimator AddAnimationsFromAtlas(SpriteAtlas atlas)
	{
		for (var i = 0; i < atlas.AnimationNames.Length; i++)
			Animations.Add(atlas.AnimationNames[i], atlas.SpriteAnimations[i]);
		return this;
	}

	/// <summary>
	/// Adds a SpriteAnimation
	/// </summary>
	public SpriteAnimator AddAnimation(string name, SpriteAnimation animation)
	{
		// if we have no sprite use the first frame we find
		if (Sprite == null && animation.Sprites.Length > 0)
			SetSprite(animation.Sprites[0]);
		Animations[name] = animation;
		return this;
	}

	public SpriteAnimator AddAnimation(string name, Sprite[] sprites, float fps = 10)
	{
		return AddAnimation(name, fps, sprites);
	}

	public SpriteAnimator AddAnimation(string name, float fps, params Sprite[] sprites)
	{
		AddAnimation(name, new SpriteAnimation(sprites, fps));
		return this;
	}

	/// <summary>
	/// checks to see if the animation is playing (i.e. the animation is active. it may still be in the paused state)
	/// </summary>
	public bool IsAnimationActive(string name)
	{
		return CurrentAnimation != null && CurrentAnimationName.Equals(name);
	}

	/// <summary>
	/// checks to see if the CurrentAnimation is running
	/// </summary>
	public bool IsRunning => AnimationState == State.Running;

	/// <summary>
	/// plays the animation with the given name and frame. If no loopMode is specified it is defaults to Loop
	/// </summary>
	public void Play(string name, LoopMode loopMode = LoopMode.Loop, int frameIndex = 0)
	{
		CurrentElapsedTime = 0;
		CurrentAnimation = Animations[name];
		CurrentAnimationName = name;
		FrameCount = CurrentAnimation.FrameRates.Length;

		SetFrame(frameIndex);

		CurrentLoopMode = loopMode;
		AnimationState = State.Running;

#if EDITOR
		PauseInEditMode(Core.IsEditMode);
#endif
	}

	/// <summary>
	/// pauses the animator
	/// </summary>
	public void Pause()
	{
		AnimationState = State.Paused;
	}

	public void UnPause()
	{
		AnimationState = State.Running;
	}

	/// <summary>
	/// stops the current animation and nulls it out
	/// </summary>
	public void Stop()
	{
		CurrentAnimation = null;
		CurrentAnimationName = null;
		CurrentFrame = 0;
		CurrentElapsedTime = 0;
		AnimationState = State.None;
	}

	/// <summary>
	/// Sets the current frame for the animation
	/// </summary>
	/// <param name="frameIndex">Index of the desired frame</param>
	public void SetFrame(int frameIndex)
	{
		frameIndex = Math.Clamp(frameIndex, 0, CurrentAnimation.Sprites.Length - 1);
		CurrentFrame = frameIndex;
		Sprite = CurrentAnimation.Sprites[frameIndex];
		FrameTimeLeft = ConvertFrameRateToSeconds(CurrentAnimation.FrameRates[frameIndex]);
	}

	/// <summary>
	/// Sets the animation as completed
	/// </summary>
	/// <param name="returnToFirstFrame">If the animation should return to the first frame before finishing</param>
	public void SetCompleted(bool returnToFirstFrame = false)
	{
		if (returnToFirstFrame) SetFrame(0);

		PingPongLoopState = PingPongLoopStates.Ping;
		_pingPongOnceAnimationStarted = false;

		CurrentElapsedTime = 0;
		AnimationState = State.Completed;
		OnAnimationCompletedEvent?.Invoke(CurrentAnimationName);
	}

	/// <summary>
	/// Checks if it needs to change the current animation frame
	/// </summary>
	/// <returns>True if it does need to change frame, false otherwise</returns>
	private bool ShouldChangeFrame()
	{
		return FrameTimeLeft <= 0;
	}

	/// <summary>
	/// Converts an animation frame rate (1/60s) to seconds
	/// </summary>
	/// <param name="frameRate"></param>
	/// <returns>The number of seconds as a float</returns>
	private float ConvertFrameRateToSeconds(float frameRate)
	{
		return 1 / (frameRate * Speed);
	}

	private void ParsePingPongLoop()
	{
		switch (PingPongLoopState)
		{
			case PingPongLoopStates.Ping:
				ParsePingLoop();
				break;
			case PingPongLoopStates.Pong:
				ParsePongLoop();
				break;
		}
	}

	private void ParsePingLoop()
	{
		var newFrame = CurrentFrame + 1;
		if (newFrame >= FrameCount)
		{
			PingPongLoopState = PingPongLoopStates.Pong;
			ParsePongLoop();
		}
		else
		{
			SetFrame(newFrame);
		}
	}

	private void ParsePongLoop()
	{
		var newFrame = CurrentFrame - 1;
		if (newFrame < 0)
		{
			PingPongLoopState = PingPongLoopStates.Ping;
			ParsePingLoop();
		}
		else
		{
			SetFrame(newFrame);
		}
	}

	/// <summary>
	/// WARNING: Can't calculate NormalizedTime for PingPong type of loop! Will return NULL in that case!
	/// </summary>
	public float? GetNormalizedTime()
	{
		if (CurrentLoopMode == LoopMode.PingPong || CurrentLoopMode == LoopMode.PingPongOnce)
		{
			Debug.Error($"Can't calculate NormalizedTime for PingPong type of Loop! Animation: {CurrentAnimationName}");
			return null;
		}

		return (CurrentFrame + 1) / (float)CurrentAnimation.Sprites.Length;
	}

	/// <summary>
	/// Loads an animation from an Aseprite file using AsepriteUtils. Only ".ase" or ".aseprite" files are accepted.
	/// </summary>
	/// <param name="animationTagName">The tag name of the animation in the Aseprite file.</param>
	/// <param name="callableAnimationName">The name to use for the animation in the animator (optional).</param>
	/// <param name="layerName">Optional layer name to filter the animation (null for all layers).</param>
	/// <exception cref="ArgumentException">Thrown if the file type is not supported.</exception>
	public void LoadAsepriteAnimation(string animationTagName, string callableAnimationName = null, string layerName = null)
	{
		var path = ResolveAsepriteLoadPath();
		if (string.IsNullOrEmpty(path))
			throw new ArgumentException("TextureFilePath must be set before loading an animation.");

		var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
		if (ext != ".ase" && ext != ".aseprite")
			throw new ArgumentException("Only .ase or .aseprite files are supported for SpriteAnimator animation loading.");

		AsepriteUtils.LoadAsepriteAnimation(Entity, path, animationTagName, callableAnimationName, layerName);
	}

	public void SubscribeToEvent(string animationName, string eventName, Action callback)
	{
	    // Check if the event exists for the given animation
	    bool eventExists = AnimationEvents.Any(e =>
	        e.AnimationName == animationName && e.Name == eventName);

	    if (!eventExists)
	        throw new InvalidOperationException(
	            $"AnimationEvent '{eventName}' does not exist for animation '{animationName}'.");

	    var key = (animationName, eventName);
	    if (!_animationEventSubscribers.TryGetValue(key, out var list))
	    {
	        list = new List<Action>();
	        _animationEventSubscribers[key] = list;
	    }
	    list.Add(callback);
	}

	public override SpriteRenderer SetSprite(Sprite sprite)
	{
		var origin = Origin;
		var customOrigin = Sprite == null ? origin != Vector2.Zero : origin != Sprite.Origin;
		base.SetSprite(sprite);
		if (customOrigin) SetOrigin(origin);
		return this;
	}
}
