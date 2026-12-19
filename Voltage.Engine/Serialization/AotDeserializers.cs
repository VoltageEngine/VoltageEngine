using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Voltage.Data;
using Voltage.Persistence;
using Voltage.Project;

namespace Voltage.Serialization
{
	/// <summary>
	/// Reflection-free deserializers for all engine types that are
	/// stored as JSON (scene data, entity data, prefabs, settings).
	/// These bypass JsonDecoder entirely and use JsonTokenReader for AOT safety.
	/// </summary>
	public static class AotDeserializers
	{
		public static ComponentData DeserializeTilemapRenderer(string json)
		{
			using var r = new JsonTokenReader(json);
			var data = new TilemapRenderer.TilemapRendererComponentData();
			if (!r.BeginObject()) return data;
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "Tileset": data.Tileset = ReadAssetReference(r); break;
					case "FallbackTileWidth": data.FallbackTileWidth = r.ReadInt(); break;
					case "FallbackTileHeight": data.FallbackTileHeight = r.ReadInt(); break;
					case "ChunkCoords": data.ChunkCoords = r.ReadArray(x => x.ReadInt()); break;
					case "ChunkData": data.ChunkData = r.ReadArray(x => x.ReadString()); break;
					case "StackCoords": data.StackCoords = r.ReadArray(x => x.ReadInt()); break;
					case "StackTiles": data.StackTiles = r.ReadArray(x => x.ReadString()); break;
					case "OrientationCoords": data.OrientationCoords = r.ReadArray(x => x.ReadInt()); break;
					case "OrientationValues": data.OrientationValues = r.ReadArray(x => (byte)x.ReadInt()); break;
					case "CollisionCoords": data.CollisionCoords = r.ReadArray(x => x.ReadInt()); break;
					case "CollisionData": data.CollisionData = r.ReadArray(x => x.ReadString()); break;
					case "FreeTiles": data.FreeTiles = r.ReadArray(x => x.ReadString()); break;
					case "PhysicsLayer": data.PhysicsLayer = r.ReadInt(); break;
					case "CollidesWithLayers": data.CollidesWithLayers = r.ReadInt(); break;
					case "IsTrigger": data.IsTrigger = r.ReadBool(); break;
					case "AutoBuildColliders": data.AutoBuildColliders = r.ReadBool(); break;
					case "LayerDepth": data.LayerDepth = r.ReadFloat(); break;
					case "RenderLayer": data.RenderLayer = r.ReadInt(); break;
					case "LocalOffset": data.LocalOffset = ReadVector2(r); break;
					case "Color": data.Color = ReadColor(r); break;
					case "Enabled": data.Enabled = r.ReadBool(); break;
					case "CanBeSelected": data.CanBeSelected = r.ReadBool(); break;
					case "UpdateOrder": data.UpdateOrder = r.ReadInt(); break;
					default: r.SkipValue(); break;
				}
			}
			return data;
		}

		public static ComponentData DeserializePointLight(string json) => ReadPointLight(json, new DeferredLighting.PointLight.PointLightComponentData());

        public static ComponentData DeserializeSpotLight(string json) => ReadPointLight(json, new DeferredLighting.SpotLight.SpotLightComponentData());

        private static ComponentData ReadPointLight(string json, DeferredLighting.PointLight.PointLightComponentData data)
        {
            using var r = new JsonTokenReader(json);
			if (!r.BeginObject()) return data;
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "Radius": data.Radius = r.ReadFloat(); break;
					case "Intensity": data.Intensity = r.ReadFloat(); break;
					case "ZPosition": data.ZPosition = r.ReadFloat(); break;
                    case "ConeAngle":
                        if (data is DeferredLighting.SpotLight.SpotLightComponentData spot) spot.ConeAngle = r.ReadFloat();
                        else r.SkipValue();
                        break;
					case "RenderLayer": data.RenderLayer = r.ReadInt(); break;
					case "LayerDepth": data.LayerDepth = r.ReadFloat(); break;
					case "LocalOffset": data.LocalOffset = ReadVector2(r); break;
					case "Enabled": data.Enabled = r.ReadBool(); break;
					case "CanBeSelected": data.CanBeSelected = r.ReadBool(); break;
					case "UpdateOrder": data.UpdateOrder = r.ReadInt(); break;
					case "DebugEnabled": data.DebugEnabled = r.ReadBool(); break;
					case "ColorR": data.ColorR = (byte)r.ReadInt(); break;
					case "ColorG": data.ColorG = (byte)r.ReadInt(); break;
					case "ColorB": data.ColorB = (byte)r.ReadInt(); break;
					case "ColorA": data.ColorA = (byte)r.ReadInt(); break;
					case "Color": data.Color = ReadColor(r); break;
					default: r.SkipValue(); break;
				}
			}
			return data;
		}
		#region SceneData

		public static SceneData DeserializeSceneData(string json)
		{
			using var r = new JsonTokenReader(json);
			return ReadSceneData(r);
		}

		private static SceneData ReadSceneData(JsonTokenReader r)
		{
			var data = new SceneData();
			if (!r.BeginObject()) return data;

			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "FormatVersion": data.FormatVersion = r.ReadInt(); break;
					case "Name": data.Name = r.ReadString(); break;
					case "FilePath": data.FilePath = r.ReadString(); break;
					case "CreatedAt": data.CreatedAt = r.ReadDateTime(); break;
					case "ModifiedAt": data.ModifiedAt = r.ReadDateTime(); break;
					case "ClearColor": data.ClearColor = ReadColor(r); break;
					case "LetterboxColor": data.LetterboxColor = ReadColor(r); break;
					case "ResolutionPolicy": data.ResolutionPolicy = r.ReadString(); break;
					case "DesignResolutionWidth": data.DesignResolutionWidth = r.ReadInt(); break;
					case "DesignResolutionHeight": data.DesignResolutionHeight = r.ReadInt(); break;
					case "HorizontalBleed": data.HorizontalBleed = r.ReadInt(); break;
					case "VerticalBleed": data.VerticalBleed = r.ReadInt(); break;
					case "EnablePostProcessing": data.EnablePostProcessing = r.ReadBool(); break;
					case "TiledMapFileName": data.TiledMapFileName = r.ReadString(); break;
					case "Entities": data.Entities = r.ReadList(ReadSceneEntityData); break;
					case "SceneComponents": data.SceneComponents = r.ReadList(ReadSceneComponentDataEntry); break;
					case "EditorData": data.EditorData = r.ReadStringDictionary(rd => rd.ReadString()); break;
					default: r.SkipValue(); break;
				}
			}
			return data;
		}

		#endregion

		#region SceneEntityData

		private static SceneData.SceneEntityData ReadSceneEntityData(JsonTokenReader r)
		{
			var data = new SceneData.SceneEntityData();
			if (!r.BeginObject()) return data;

			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "Id": data.Id = r.ReadGuid(); break;
					case "ParentId": data.ParentId = r.ReadNullableGuid(); break;
					case "InstanceType": data.InstanceType = r.ReadEnum<Entity.InstanceType>(); break;
					case "Name": data.Name = r.ReadString(); break;
					case "Position": data.Position = ReadVector2(r); break;
					case "Rotation": data.Rotation = r.ReadFloat(); break;
					case "Scale": data.Scale = ReadVector2(r); break;
					case "ParentEntityName": data.ParentEntityName = r.ReadString(); break;
					case "Enabled": data.Enabled = r.ReadBool(); break;
					case "UpdateOrder": data.UpdateOrder = r.ReadInt(); break;
					case "Tag": data.Tag = r.ReadInt(); break;
					case "IsSelectableInEditor": data.IsSelectableInEditor = r.ReadBool(); break;
					case "DebugRenderEnabled": data.DebugRenderEnabled = r.ReadBool(); break;
					case "OriginalPrefabName": data.OriginalPrefabName = r.ReadString(); break;
					case "OriginalPrefabGuid": data.OriginalPrefabGuid = r.ReadNullableGuid(); break;
					case "PrefabOverrides":
					{
						var list = r.ReadList(rd => rd.ReadString());
						data.PrefabOverrides = list != null ? new System.Collections.Generic.HashSet<string>(list) : null;
						break;
					}
					case "RemovedPrefabComponents": data.RemovedPrefabComponents = r.ReadList(rd => rd.ReadString()); break;
					case "EntityData": data.EntityData = r.ReadObject(ReadEntityData); break;
					default: r.SkipValue(); break;
				}
			}
			return data;
		}

		#endregion

		#region EntityData

		private static EntityData ReadEntityData(JsonTokenReader r)
		{
			var data = new EntityData();
			if (!r.BeginObject()) return data;

			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "ComponentDataList":
						data.ComponentDataList = r.ReadList(ReadComponentDataEntry);
						break;
					default: r.SkipValue(); break;
				}
			}
			return data;
		}

		#endregion

		#region ComponentDataEntry

		private static ComponentDataEntry ReadComponentDataEntry(JsonTokenReader r)
		{
			var entry = new ComponentDataEntry();
			if (!r.BeginObject()) return entry;

			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "ComponentTypeName": entry.ComponentTypeName = r.ReadString(); break;
					case "ComponentName": entry.ComponentName = r.ReadString(); break;
						case "ComponentId": entry.ComponentId = r.ReadString(); break;
					case "DataTypeName": entry.DataTypeName = r.ReadString(); break;
					case "Json": entry.Json = r.ReadString(); break;
					default: r.SkipValue(); break;
				}
			}
			return entry;
		}

		#endregion

		#region SceneComponentDataEntry

		private static SceneComponentDataEntry ReadSceneComponentDataEntry(JsonTokenReader r)
		{
			var entry = new SceneComponentDataEntry();
			if (!r.BeginObject()) return entry;

			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "ComponentTypeName": entry.ComponentTypeName = r.ReadString(); break;
					case "ComponentName":     entry.ComponentName     = r.ReadString(); break;
						case "ComponentId":       entry.ComponentId       = r.ReadString(); break;
					case "DataTypeName":      entry.DataTypeName      = r.ReadString(); break;
					case "Json":              entry.Json              = r.ReadString(); break;
					default: r.SkipValue(); break;
				}
			}
			return entry;
		}

		#endregion

		#region PrefabData

		public static PrefabData DeserializePrefabData(string json)
		{
			using var r = new JsonTokenReader(json);
			return ReadPrefabData(r);
		}

		private static PrefabData ReadPrefabData(JsonTokenReader r)
		{
			var data = new PrefabData();
			if (!r.BeginObject()) return data;

			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "Id": data.Id = r.ReadGuid(); break;
					case "InstanceType": data.InstanceType = r.ReadEnum<Entity.InstanceType>(); break;
					case "Name": data.Name = r.ReadString(); break;
					case "Rotation": data.Rotation = r.ReadFloat(); break;
					case "Scale": data.Scale = ReadVector2(r); break;
					case "EntityData": data.EntityData = r.ReadObject(ReadEntityData); break;
					case "Enabled": data.Enabled = r.ReadBool(); break;
					case "UpdateOrder": data.UpdateOrder = r.ReadInt(); break;
					case "Tag": data.Tag = r.ReadInt(); break;
					case "DebugRenderEnabled": data.DebugRenderEnabled = r.ReadBool(); break;
					case "ChildEntities":
						data.ChildEntities = r.ReadList(ReadSceneEntityData);
						break;
					default: r.SkipValue(); break;
				}
			}
			return data;
		}

		#endregion

		#region ProjectSettings

		public static ProjectSettings DeserializeProjectSettings(string json)
		{
			using var r = new JsonTokenReader(json);
			return ReadProjectSettings(r);
		}

		private static ProjectSettings ReadProjectSettings(JsonTokenReader r)
		{
			var data = new ProjectSettings();
			if (!r.BeginObject()) return data;

			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "InitialScene": data.InitialScene = r.ReadString(); break;
					case "Display": data.Display = r.ReadObject(ReadDisplaySettings); break;
					case "Audio": data.Audio = r.ReadObject(ReadAudioSettings); break;
					case "DesignResolution": data.DesignResolution = r.ReadObject(ReadDesignResolutionSettings); break;
					case "Physics": data.Physics = r.ReadObject(ReadPhysicsSettings); break;
					case "Rendering": data.Rendering = r.ReadObject(ReadRenderingSettings); break;
					case "Entities": data.Entities = r.ReadObject(ReadEntitySettings); break;
					case "ContentDirectory": data.ContentDirectory = r.ReadString(); break;
					case "AssetBuild": data.AssetBuild = r.ReadObject(ReadAssetBuildSettings); break;
					case "Loading": data.Loading = r.ReadObject(ReadLoadingSettings); break;
					case "HitchDetection": data.HitchDetection = r.ReadObject(ReadHitchDetectionSettings); break;
					case "BuildScenes": data.BuildScenes = r.ReadList(ReadSceneBuildRule); break;
					default: r.SkipValue(); break;
				}
			}
			return data;
		}

		private static ProjectSettings.LoadingSettings ReadLoadingSettings(JsonTokenReader r)
		{
			var s = new ProjectSettings.LoadingSettings();
			if (!r.BeginObject()) return s;
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "Enabled": s.Enabled = r.ReadBool(); break;
					case "Label": s.Label = r.ReadString(); break;
					case "Font": s.Font = r.ReadString(); break;
					case "Margin": s.Margin = r.ReadInt(); break;
					case "Sparks": s.Sparks = r.ReadInt(); break;
					case "SparkSpeed": s.SparkSpeed = r.ReadFloat(); break;
					case "TextColor": s.TextColor = ReadColor(r); break;
					case "SparkColor": s.SparkColor = ReadColor(r); break;
					default: r.SkipValue(); break;
				}
			}
			return s;
		}

		private static ProjectSettings.HitchDetectionSettings ReadHitchDetectionSettings(JsonTokenReader r)
		{
			var s = new ProjectSettings.HitchDetectionSettings();
			if (!r.BeginObject()) return s;
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "Editor": s.Editor = r.ReadBool(); break;
					case "DebugBuilds": s.DebugBuilds = r.ReadBool(); break;
					default: r.SkipValue(); break;
				}
			}
			return s;
		}

		private static ProjectSettings.SceneBuildRule ReadSceneBuildRule(JsonTokenReader r)
		{
			var rule = new ProjectSettings.SceneBuildRule();
			if (!r.BeginObject()) return rule;
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "Scene": rule.Scene = r.ReadString(); break;
					case "Debug": rule.Debug = r.ReadBool(); break;
					case "Release": rule.Release = r.ReadBool(); break;
					default: r.SkipValue(); break;
				}
			}
			return rule;
		}

		private static ProjectSettings.AssetBuildSettings ReadAssetBuildSettings(JsonTokenReader r)
		{
			var s = new ProjectSettings.AssetBuildSettings();
			if (!r.BeginObject()) return s;
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "Enabled": s.Enabled = r.ReadBool(); break;
					case "Platform": s.Platform = r.ReadString(); break;
					case "Compress": s.Compress = r.ReadBool(); break;
					case "PremultiplyAlpha": s.PremultiplyAlpha = r.ReadBool(); break;
					case "TextureFormat": s.TextureFormat = r.ReadString(); break;
					case "CompileAudio": s.CompileAudio = r.ReadBool(); break;
					case "Include": s.Include = r.ReadList(rd => rd.ReadString()); break;
					case "Exclude": s.Exclude = r.ReadList(rd => rd.ReadString()); break;
					case "Rules": s.Rules = r.ReadList(rd => rd.ReadObject(ReadAssetBuildRule)); break;
					default: r.SkipValue(); break;
				}
			}
			return s;
		}

		private static ProjectSettings.AssetBuildRule ReadAssetBuildRule(JsonTokenReader r)
		{
			var rule = new ProjectSettings.AssetBuildRule();
			if (!r.BeginObject()) return rule;
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "Name": rule.Name = r.ReadString(); break;
					case "Extensions": rule.Extensions = r.ReadList(rd => rd.ReadString()); break;
					case "Action": rule.Action = r.ReadString(); break;
					case "Importer": rule.Importer = r.ReadString(); break;
					case "Processor": rule.Processor = r.ReadString(); break;
					case "Parameters": rule.Parameters = r.ReadList(rd => rd.ReadString()); break;
					case "Assembly": rule.Assembly = r.ReadString(); break;
					default: r.SkipValue(); break;
				}
			}
			return rule;
		}

		private static ProjectSettings.DisplaySettings ReadDisplaySettings(JsonTokenReader r)
		{
			var s = new ProjectSettings.DisplaySettings();
			if (!r.BeginObject()) return s;
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "ScreenWidth": s.ScreenWidth = r.ReadInt(); break;
					case "ScreenHeight": s.ScreenHeight = r.ReadInt(); break;
					case "IsFullscreen": s.IsFullscreen = r.ReadBool(); break;
					case "EnableVSync": s.EnableVSync = r.ReadBool(); break;
					default: r.SkipValue(); break;
				}
			}
			return s;
		}

		private static ProjectSettings.AudioSettings ReadAudioSettings(JsonTokenReader r)
		{
			var s = new ProjectSettings.AudioSettings();
			if (!r.BeginObject()) return s;
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "MasterVolume": s.MasterVolume = r.ReadFloat(); break;
					case "MusicVolume": s.MusicVolume = r.ReadFloat(); break;
					case "SFXVolume": s.SFXVolume = r.ReadFloat(); break;
					default: r.SkipValue(); break;
				}
			}
			return s;
		}

		private static ProjectSettings.DesignResolutionSettings ReadDesignResolutionSettings(JsonTokenReader r)
		{
			var s = new ProjectSettings.DesignResolutionSettings();
			if (!r.BeginObject()) return s;
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "Width": s.Width = r.ReadInt(); break;
					case "Height": s.Height = r.ReadInt(); break;
					case "ResolutionPolicy": s.ResolutionPolicy = r.ReadEnum<Scene.SceneResolutionPolicy>(); break;
					case "HorizontalBleed": s.HorizontalBleed = r.ReadInt(); break;
					case "VerticalBleed": s.VerticalBleed = r.ReadInt(); break;
					default: r.SkipValue(); break;
				}
			}
			return s;
		}

		private static ProjectSettings.PhysicsSettings ReadPhysicsSettings(JsonTokenReader r)
		{
			var s = new ProjectSettings.PhysicsSettings();
			if (!r.BeginObject()) return s;
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "PhysicsLayers":
						s.PhysicsLayers = r.ReadStringDictionary(rd => rd.ReadInt());
						break;
					default: r.SkipValue(); break;
				}
			}
			return s;
		}

		private static ProjectSettings.RenderingSettings ReadRenderingSettings(JsonTokenReader r)
		{
			var s = new ProjectSettings.RenderingSettings();
			if (!r.BeginObject()) return s;
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "SmoothPixelArt": s.SmoothPixelArt = r.ReadBool(); break;
					case "SmoothPixelArtFixedFrame": s.SmoothPixelArtFixedFrame = r.ReadBool(); break;
					case "SmoothPixelArtMaxScale": s.SmoothPixelArtMaxScale = r.ReadInt(); break;
					case "DeferredLighting": s.DeferredLighting = r.ReadBool(); break;
					case "AmbientLightColor": s.AmbientLightColor = ReadColor(r); break;
					case "RenderOrderVersion": s.RenderOrderVersion = r.ReadInt(); break;
					case "GraphicsBackend": s.GraphicsBackend = r.ReadEnum<GraphicsApi>(); break;
					case "RenderingLayers":
						s.RenderingLayers = r.ReadStringDictionary(rd => rd.ReadInt());
						break;
					case "BackgroundClearColor": s.BackgroundClearColor = ReadColor(r); break;
					default: r.SkipValue(); break;
				}
			}
			return s;
		}

		private static ProjectSettings.EntitySettings ReadEntitySettings(JsonTokenReader r)
		{
			var s = new ProjectSettings.EntitySettings();
			if (!r.BeginObject()) return s;
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "EntityTags":
						s.EntityTags = r.ReadStringDictionary(rd => rd.ReadInt());
						break;
					default: r.SkipValue(); break;
				}
			}
			return s;
		}

		#endregion

		#region Primitive readers — public so source-generated deserializers can call them

		public static Vector2 ReadVector2(JsonTokenReader r)
		{
			var v = new Vector2();
			if (!r.BeginObject()) return v;
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "X": v.X = r.ReadFloat(); break;
					case "Y": v.Y = r.ReadFloat(); break;
					default: r.SkipValue(); break;
				}
			}
			return v;
		}

		public static Color ReadColor(JsonTokenReader r)
		{
			int red = 0, green = 0, blue = 0, alpha = 255;
			if (!r.BeginObject()) return new Color(red, green, blue, alpha);
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "R": red = r.ReadInt(); break;
					case "G": green = r.ReadInt(); break;
					case "B": blue = r.ReadInt(); break;
					case "A": alpha = r.ReadInt(); break;
					default: r.SkipValue(); break;
				}
			}
			return new Color(red, green, blue, alpha);
		}

		/// <summary>
		/// AOT-safe reader for RectangleF. Used by source-generated ComponentData deserializers.
		/// </summary>
		public static RectangleF ReadRectangleF(JsonTokenReader r)
		{
			float x = 0, y = 0, width = 0, height = 0;
			if (!r.BeginObject()) return new RectangleF(x, y, width, height);
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "X": x = r.ReadFloat(); break;
					case "Y": y = r.ReadFloat(); break;
					case "Width": width = r.ReadFloat(); break;
					case "Height": height = r.ReadFloat(); break;
					default: r.SkipValue(); break;
				}
			}
			return new RectangleF(x, y, width, height);
		}

		/// <summary>
		/// AOT-safe reader for ComponentReference. Used by source-generated ComponentData deserializers.
		/// </summary>
		public static ComponentReference ReadComponentReference(JsonTokenReader r)
		{
			var v = new ComponentReference();
			if (!r.BeginObject()) return v;
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "EntityPersistentId": v.EntityPersistentId = r.ReadString(); break;
					case "EntityName":         v.EntityName = r.ReadString(); break;
					case "ComponentId":        v.ComponentId = r.ReadString(); break;
						case "ComponentTypeName":  v.ComponentTypeName = r.ReadString(); break;
					case "ComponentName":      v.ComponentName = r.ReadString(); break;
					default: r.SkipValue(); break;
				}
			}
			return v;
		}

		/// <summary>
		/// AOT-safe reader for EntityReference. Used by source-generated ComponentData deserializers.
		/// </summary>
		public static EntityReference ReadEntityReference(JsonTokenReader r)
		{
			var v = new EntityReference();
			if (!r.BeginObject()) return v;
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "EntityPersistentId": v.EntityPersistentId = r.ReadString(); break;
					case "EntityName":         v.EntityName = r.ReadString(); break;
					default: r.SkipValue(); break;
				}
			}
			return v;
		}

		/// <summary>
		/// AOT-safe reader for PrefabReference. Used by source-generated ComponentData deserializers.
		/// </summary>
		public static AssetReference ReadAssetReference(JsonTokenReader r)
		{
			var v = new AssetReference();
			if (!r.BeginObject()) return v;
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "AssetGuid":
						var guidStr = r.ReadString();
						if (System.Guid.TryParse(guidStr, out var g)) v.AssetGuid = g;
						break;
					case "AssetPath": v.AssetPath = r.ReadString(); break;
					case "AssetName": v.AssetName = r.ReadString(); break;
					default: r.SkipValue(); break;
				}
			}
			return v;
		}

		public static PrefabReference ReadPrefabReference(JsonTokenReader r)
		{
			var v = new PrefabReference();
			if (!r.BeginObject()) return v;
			while (r.ReadNextKey(out var key))
			{
				switch (key)
				{
					case "PrefabGuid":
						var guidStr = r.ReadString();
						if (System.Guid.TryParse(guidStr, out var g)) v.PrefabGuid = g;
						break;
					case "PrefabPath": v.PrefabPath = r.ReadString(); break;
					case "PrefabName": v.PrefabName = r.ReadString(); break;
					default: r.SkipValue(); break;
				}
			}
			return v;
		}

		#endregion
	}
}
