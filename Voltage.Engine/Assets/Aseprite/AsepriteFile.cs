using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace Voltage.Aseprite;

/// <summary>
/// Represents the contents loaded from an Aseprite file.
/// </summary>
public sealed partial class AsepriteFile
{
	/// <summary>
	/// The width, in pixels, defined for the canvas of the Aseprite image.
	/// </summary>
	/// <remarks>
	/// This is also the width of every frame.
	/// </remarks>
	public readonly int CanvasWidth;

	/// <summary>
	/// The height, in pixels, defined for the canvas of the Aseprite image.
	/// </summary>
	/// <remarks>
	/// This is also the height of every frame.
	/// </remarks>
	public readonly int CanvasHeight;

	/// <summary>
	/// The color depth mode used for the image in Aseprite which defines the total number of bits per pixel.
	/// </summary>
	public readonly AsepriteColorDepth ColorDepth;

	/// <summary>
	/// A collection of all frame elements in the Aseprite file.  Order of elements is from first-to-last.
	/// </summary>
	public readonly List<AsepriteFrame> Frames;

	/// <summary>
	/// A collection of all layer elements in the Aseprite file.  Order of elements is from bottom-to-top.
	/// </summary>
	public readonly List<AsepriteLayer> Layers;

	/// <summary>
	/// A collection of all tag elements from the Aseprite file.  Order of elements is as defined in the Aseprite UI
	/// from left-to-right.
	/// </summary>
	public readonly List<AsepriteTag> Tags;

	/// <summary>
	/// A collection of all slice elements from the Aseprite file.  Order of elements is in the order they were
	/// created in Aseprite.
	/// </summary>
	public readonly List<AsepriteSlice> Slices;

	/// <summary>
	/// A collection of any warnings issued when parsing the Aseprite file.  You can use this to see if there were
	/// any non-fatal errors that occurred while parsing the file.
	/// </summary>
	public readonly List<string> Warnings;

	/// <summary>
	/// The palette data from the Aseprite file containing the palette information and colors.
	/// </summary>
	public readonly AsepritePalette Palette;

	/// <summary>
	/// The custom user data that was set in the sprite properties in Aseprite.
	/// </summary>
	public AsepriteUserData UserData { get; }

	/// <summary>
	/// The name of this Aseprite file (without extension)
	/// </summary>
	public readonly string Name;

	internal AsepriteFile(string name, AsepritePalette palette, int width, int height, AsepriteColorDepth colorDepth,
		List<AsepriteFrame> frames, List<AsepriteLayer> layers, List<AsepriteTag> tags, List<AsepriteSlice> slices,
		List<string> warnings)
	{
		Name = name;
		CanvasWidth = width;
		CanvasHeight = height;
		ColorDepth = colorDepth;
		Frames = frames;
		Layers = layers;
		Tags = tags;
		Slices = slices;
		Warnings = warnings;
		Palette = palette;
	}

	// Decoded cels are the largest managed allocation of a loaded scene, and after the textures are built
	// almost nothing reads them again. A file that can be read back drops them when idle.
	private const long PixelIdleMs = 8000;
	// Weak, so an unloaded file is not kept alive by waiting for its trim.
	private static readonly List<WeakReference<AsepriteFile>> _holdingPixels = new();
	private static long _lastTrim;
	private Func<AsepriteFile> _reload;
	private long _pixelsUsedAt;
	private bool _pixelsReleased;

	/// <summary>Total bytes of decoded cel pixels this file holds right now.</summary>
	public long PixelBytesHeld
	{
		get
		{
			long bytes = 0;
			foreach (var frame in Frames)
				foreach (var cel in frame.Cels)
					if (cel is AsepriteImageCel { _pixels: not null } image) bytes += image._pixels.Length * 4L;
			return bytes;
		}
	}

	/// <summary>Lets this file drop its cel pixels when idle; <paramref name="reload"/> must return the same file read again.</summary>
	internal void AllowPixelRelease(Func<AsepriteFile> reload)
	{
		if (_reload != null || reload == null) return;
		_reload = reload;
		_pixelsUsedAt = Environment.TickCount64;
		foreach (var frame in Frames)
			foreach (var cel in frame.Cels)
				if (cel is AsepriteImageCel image) image.Owner = this;
		lock (_holdingPixels) _holdingPixels.Add(new WeakReference<AsepriteFile>(this));
	}

	internal Color[] PixelsOf(AsepriteImageCel cel)
	{
		_pixelsUsedAt = Environment.TickCount64;
		return cel._pixels ?? RestorePixels(cel);
	}

	private Color[] RestorePixels(AsepriteImageCel wanted)
	{
		AsepriteFile fresh = null;
		try { fresh = _reload(); }
		catch (Exception) { }
		// Filled and handed out under the trim's lock, so a trim on another thread cannot empty the cel in between.
		lock (_holdingPixels)
		{
		for (int f = 0; f < Frames.Count; f++)
		{
			var cels = Frames[f].Cels;
			var freshCels = fresh != null && f < fresh.Frames.Count ? fresh.Frames[f].Cels : null;
			for (int c = 0; c < cels.Count; c++)
			{
				if (cels[c] is not AsepriteImageCel image || image._pixels != null) continue;
				var source = freshCels != null && c < freshCels.Count ? (freshCels[c] as AsepriteImageCel)?._pixels : null;
				// A source edited on disk since this copy was read no longer lines up; its cels come back blank.
				image._pixels = source != null && source.Length == image.Width * image.Height ? source : new Color[image.Width * image.Height];
			}
		}
		if (_pixelsReleased)
		{
			_pixelsReleased = false;
			_holdingPixels.Add(new WeakReference<AsepriteFile>(this));
		}
		_pixelsUsedAt = Environment.TickCount64;
		return wanted._pixels ??= new Color[wanted.Width * wanted.Height];
		}
	}

	/// <summary>Drops the pixels of every releasable file that has been idle; called once per frame.</summary>
	internal static void TrimIdlePixels(bool loading, bool all = false)
	{
		long now = Environment.TickCount64;
		if (!all && (loading || now - _lastTrim < 1000)) return;
		_lastTrim = now;
		lock (_holdingPixels)
		{
			for (int i = _holdingPixels.Count - 1; i >= 0; i--)
			{
				if (!_holdingPixels[i].TryGetTarget(out var file)) { _holdingPixels.RemoveAt(i); continue; }
				if (!all && now - file._pixelsUsedAt < PixelIdleMs) continue;
				foreach (var frame in file.Frames)
					foreach (var cel in frame.Cels)
						if (cel is AsepriteImageCel image) image._pixels = null;
				file._pixelsReleased = true;
				_holdingPixels.RemoveAt(i);
			}
		}
	}
}
