using System;
using System.Numerics;
using ImGuiNET;
using Voltage.Editor.Gateway;
using Voltage.Editor.Utils;

namespace Voltage.Editor.ImGuiCore;

/// <summary>ImGui widgets that also report themselves to <see cref="UiRegistry"/>; same signatures as ImGui.NET so call sites only change the class name.</summary>
public static partial class Gui
{
	public static bool Begin(string name) => Window(ImGui.Begin(name), name);

	public static bool Begin(string name, ImGuiWindowFlags flags) => Window(ImGui.Begin(name, flags), name);

	public static bool Begin(string name, ref bool open) => Window(ImGui.Begin(name, ref open), name);

	public static bool Begin(string name, ref bool open, ImGuiWindowFlags flags) => Window(ImGui.Begin(name, ref open, flags), name);

	public static void End()
	{
		ImGui.End();
		UiRegistry.PopWindow("window");
	}

	public static bool BeginMainMenuBar()
	{
		var open = ImGui.BeginMainMenuBar();
		if (open)
			UiRegistry.PushWindow("menubar", "MainMenuBar", true);
		return open;
	}

	public static void EndMainMenuBar()
	{
		ImGui.EndMainMenuBar();
		UiRegistry.PopWindow("menubar");
	}

	public static bool BeginPopup(string id) => Popup(ImGui.BeginPopup(id), "popup", id);

	public static bool BeginPopup(string id, ImGuiWindowFlags flags) => Popup(ImGui.BeginPopup(id, flags), "popup", id);

	public static bool BeginPopupModal(string name) => Popup(ImGui.BeginPopupModal(name), "modal", name);

	public static bool BeginPopupModal(string name, ref bool open) => Popup(ImGui.BeginPopupModal(name, ref open), "modal", name);

	public static bool BeginPopupModal(string name, ref bool open, ImGuiWindowFlags flags) => Popup(ImGui.BeginPopupModal(name, ref open, flags), "modal", name);

	public static bool BeginPopupContextItem() => Popup(ImGui.BeginPopupContextItem(), "popup", UiRegistry.ContextPopupName(true));

	public static bool BeginPopupContextItem(string id) => Popup(ImGui.BeginPopupContextItem(id), "popup", id);

	public static bool BeginPopupContextItem(string id, ImGuiPopupFlags flags) => Popup(ImGui.BeginPopupContextItem(id, flags), "popup", id);

	public static bool BeginPopupContextWindow() => Popup(ImGui.BeginPopupContextWindow(), "popup", UiRegistry.ContextPopupName(false));

	public static bool BeginPopupContextWindow(string id) => Popup(ImGui.BeginPopupContextWindow(id), "popup", id);

	public static bool BeginPopupContextWindow(string id, ImGuiPopupFlags flags) => Popup(ImGui.BeginPopupContextWindow(id, flags), "popup", id);

	public static void EndPopup()
	{
		ImGui.EndPopup();
		UiRegistry.PopWindow("popup", "modal");
	}

	public static bool BeginMenu(string label) => Menu(ImGui.BeginMenu(label), label, true);

	public static bool BeginMenu(string label, bool enabled) => Menu(ImGui.BeginMenu(label, enabled), label, enabled);

	public static void EndMenu()
	{
		ImGui.EndMenu();
		UiRegistry.PopMenu();
	}

	public static bool MenuItem(string label) => Item(ImGui.MenuItem(label), "menuItem", label);

	public static bool MenuItem(string label, bool enabled) => Item(ImGui.MenuItem(label, enabled), "menuItem", label, enabled);

	public static bool MenuItem(string label, string shortcut) => Item(ImGui.MenuItem(label, shortcut), "menuItem", label);

	public static bool MenuItem(string label, string shortcut, bool selected) => Item(ImGui.MenuItem(label, shortcut, selected), "menuItem", label);

	public static bool MenuItem(string label, string shortcut, bool selected, bool enabled) => Item(ImGui.MenuItem(label, shortcut, selected, enabled), "menuItem", label, enabled);

	public static bool MenuItem(string label, string shortcut, ref bool selected) => Item(ImGui.MenuItem(label, shortcut, ref selected), "menuItem", label);

	public static bool MenuItem(string label, string shortcut, ref bool selected, bool enabled) => Item(ImGui.MenuItem(label, shortcut, ref selected, enabled), "menuItem", label, enabled);

	public static bool Button(string label) => Item(DrawButton(label, Vector2.Zero), "button", label);

	public static bool Button(string label, Vector2 size)
	{
		return Item(DrawButton(label, size), "button", label);
	}
	internal static bool CaptionButton(string label, string caption) => Item(ImGui.Button(caption + "###" + label), "button", label);

	public static bool IconButton(string label, string glyph, ImFontPtr font, Vector2 size, bool selected = false)
	{
		// A real ImGui button retains keyboard navigation, focus feedback and the gateway's stable label.
		if (selected) ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetStyle().Colors[(int)ImGuiCol.HeaderActive]);
		var pressed = Item(ImGui.Button("##" + label, size), "button", label);
		if (selected) ImGui.PopStyleColor();
		var glyphSize = font.CalcTextSizeA(font.FontSize, float.MaxValue, 0, glyph);
		var position = ImGui.GetItemRectMin() + (size - glyphSize) * 0.5f;
		position = new Vector2(System.MathF.Floor(position.X), System.MathF.Floor(position.Y));
		ImGui.GetWindowDrawList().AddText(font, font.FontSize, position, ImGui.GetColorU32(ImGuiCol.Text), glyph);
		return pressed;
	}

	/// <summary>A frame-height button showing an icon glyph followed by text.</summary>
	public static bool IconTextButton(string label, string glyph, ImFontPtr font, string text)
	{
		var style = ImGui.GetStyle();
		var glyphSize = font.CalcTextSizeA(font.FontSize, float.MaxValue, 0, glyph);
		var textSize = ImGui.CalcTextSize(text);
		var size = new Vector2(IconTextButtonWidth(glyph, font, text), ImGui.GetFrameHeight());
		var pressed = Item(ImGui.Button("##" + label, size), "button", label);
		var min = ImGui.GetItemRectMin();
		var color = ImGui.GetColorU32(ImGuiCol.Text);
		var draw = ImGui.GetWindowDrawList();
		draw.AddText(font, font.FontSize, Snap(min + new Vector2(style.FramePadding.X, (size.Y - glyphSize.Y) * 0.5f)), color, glyph);
		draw.AddText(Snap(min + new Vector2(style.FramePadding.X + glyphSize.X + style.ItemInnerSpacing.X, (size.Y - textSize.Y) * 0.5f)), color, text);
		return pressed;
		static Vector2 Snap(Vector2 v) => new(System.MathF.Floor(v.X), System.MathF.Floor(v.Y));
	}

	public static float IconTextButtonWidth(string glyph, ImFontPtr font, string text) =>
		font.CalcTextSizeA(font.FontSize, float.MaxValue, 0, glyph).X + ImGui.GetStyle().ItemInnerSpacing.X
		+ ImGui.CalcTextSize(text).X + ImGui.GetStyle().FramePadding.X * 2;

	public static bool SmallButton(string label) => Item(ImGui.SmallButton(WrappedLabel(label, ImGui.GetStyle().FramePadding.X * 2)), "button", label);

	public static bool InvisibleButton(string id, Vector2 size) => Item(ImGui.InvisibleButton(id, size), "button", id);

	public static bool InvisibleButton(string id, Vector2 size, ImGuiButtonFlags flags) => Item(ImGui.InvisibleButton(id, size, flags), "button", id);

	public static bool ArrowButton(string id, ImGuiDir dir) => Item(ImGui.ArrowButton(id, dir), "button", id);

	public static bool ImageButton(string id, IntPtr texture, Vector2 size) => Item(ImGui.ImageButton(id, texture, size), "button", id);

	public static bool ImageButton(string id, IntPtr texture, Vector2 size, Vector2 uv0) => Item(ImGui.ImageButton(id, texture, size, uv0), "button", id);

	public static bool ImageButton(string id, IntPtr texture, Vector2 size, Vector2 uv0, Vector2 uv1) => Item(ImGui.ImageButton(id, texture, size, uv0, uv1), "button", id);

	public static bool ImageButton(string id, IntPtr texture, Vector2 size, Vector2 uv0, Vector2 uv1, Vector4 bg) => Item(ImGui.ImageButton(id, texture, size, uv0, uv1, bg), "button", id);

	public static bool ImageButton(string id, IntPtr texture, Vector2 size, Vector2 uv0, Vector2 uv1, Vector4 bg, Vector4 tint) => Item(ImGui.ImageButton(id, texture, size, uv0, uv1, bg, tint), "button", id);

	public static bool Selectable(string label) => Item(ImGui.Selectable(label), "selectable", label);

	public static bool Selectable(string label, bool selected) => Item(ImGui.Selectable(label, selected), "selectable", label);

	public static bool Selectable(string label, bool selected, ImGuiSelectableFlags flags) => Item(ImGui.Selectable(label, selected, flags), "selectable", label);

	public static bool Selectable(string label, bool selected, ImGuiSelectableFlags flags, Vector2 size) => Item(ImGui.Selectable(label, selected, flags, size), "selectable", label);
	internal static bool CaptionSelectable(string label, string caption, bool selected, ImGuiSelectableFlags flags, Vector2 size) =>
		Item(ImGui.Selectable(caption.Length == 0 ? HiddenId(label) : caption + "###" + label, selected, flags, size), "selectable", label);

	// Drawn for every asset row on every frame, so the id string is built once per label.
	private static readonly System.Collections.Generic.Dictionary<string, string> _hiddenIds = new();
	private static string HiddenId(string label)
	{
		if (_hiddenIds.TryGetValue(label, out var id)) return id;
		if (_hiddenIds.Count > 8192) _hiddenIds.Clear();
		return _hiddenIds[label] = "###" + label;
	}

	public static bool Selectable(string label, ref bool selected) => Item(ImGui.Selectable(label, ref selected), "selectable", label);

	public static bool Selectable(string label, ref bool selected, ImGuiSelectableFlags flags) => Item(ImGui.Selectable(label, ref selected, flags), "selectable", label);

	public static bool Selectable(string label, ref bool selected, ImGuiSelectableFlags flags, Vector2 size) => Item(ImGui.Selectable(label, ref selected, flags, size), "selectable", label);

	public static bool Checkbox(string label, ref bool value) => Item(ImGui.Checkbox(WrappedLabel(label, ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X), ref value), "checkbox", label);

	public static bool RadioButton(string label, bool active) => Item(ImGui.RadioButton(WrappedLabel(label, ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X), active), "radio", label);

	public static bool RadioButton(string label, ref int value, int button) => Item(ImGui.RadioButton(WrappedLabel(label, ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X), ref value, button), "radio", label);

	public static bool TreeNode(string label) => Item(ImGui.TreeNode(label), "tree", label);

	public static bool TreeNode(string id, string text) => Item(ImGui.TreeNode(id, text), "tree", text);

	public static bool TreeNodeEx(string label) => Item(ImGui.TreeNodeEx(label), "tree", label);

	public static bool TreeNodeEx(string label, ImGuiTreeNodeFlags flags) => Item(ImGui.TreeNodeEx(label, flags), "tree", label);

	public static bool TreeNodeEx(string id, ImGuiTreeNodeFlags flags, string text) => Item(ImGui.TreeNodeEx(id, flags, text), "tree", text);

	public static bool CollapsingHeader(string label) => DrawHeader(label, ImGuiTreeNodeFlags.None);

	public static bool CollapsingHeader(string label, ImGuiTreeNodeFlags flags) => DrawHeader(label, flags);

	public static bool CollapsingHeader(string label, ref bool visible) => DrawHeader(label, ref visible, ImGuiTreeNodeFlags.None);

	public static bool CollapsingHeader(string label, ref bool visible, ImGuiTreeNodeFlags flags) => DrawHeader(label, ref visible, flags);

	public static bool BeginTabItem(string label) => Item(ImGui.BeginTabItem(label), "tab", label);

	public static bool BeginTabItem(string label, ref bool open) => Item(ImGui.BeginTabItem(label, ref open), "tab", label);

	public static bool BeginTabItem(string label, ref bool open, ImGuiTabItemFlags flags) => Item(ImGui.BeginTabItem(label, ref open, flags), "tab", label);

	public static bool InputText(string label, ref string input, uint maxLength) => Item(ImGui.InputText(FieldLabel(label, ImGui.CalcTextSize("000000000000").X + ImGui.GetStyle().FramePadding.X * 2), ref input, maxLength), "input", label);

	public static bool InputText(string label, ref string input, uint maxLength, ImGuiInputTextFlags flags) => Item(ImGui.InputText(FieldLabel(label, ImGui.CalcTextSize("000000000000").X + ImGui.GetStyle().FramePadding.X * 2), ref input, maxLength, flags), "input", label);

	public static bool InputText(string label, ref string input, uint maxLength, ImGuiInputTextFlags flags, ImGuiInputTextCallback callback) => Item(ImGui.InputText(FieldLabel(label, ImGui.CalcTextSize("000000000000").X + ImGui.GetStyle().FramePadding.X * 2), ref input, maxLength, flags, callback), "input", label);

	public static bool InputText(string label, ref string input, uint maxLength, ImGuiInputTextFlags flags, ImGuiInputTextCallback callback, IntPtr userData) => Item(ImGui.InputText(FieldLabel(label, ImGui.CalcTextSize("000000000000").X + ImGui.GetStyle().FramePadding.X * 2), ref input, maxLength, flags, callback, userData), "input", label);

	public static bool InputTextWithHint(string label, string hint, ref string input, uint maxLength) => Item(ImGui.InputTextWithHint(FieldLabel(label, ImGui.CalcTextSize("000000000000").X + ImGui.GetStyle().FramePadding.X * 2), hint, ref input, maxLength), "input", label);

	public static bool InputTextWithHint(string label, string hint, ref string input, uint maxLength, ImGuiInputTextFlags flags) => Item(ImGui.InputTextWithHint(FieldLabel(label, ImGui.CalcTextSize("000000000000").X + ImGui.GetStyle().FramePadding.X * 2), hint, ref input, maxLength, flags), "input", label);

	public static bool InputTextMultiline(string label, ref string input, uint maxLength, Vector2 size) => Item(ImGui.InputTextMultiline(label, ref input, maxLength, size), "input", label);

	public static bool InputTextMultiline(string label, ref string input, uint maxLength, Vector2 size, ImGuiInputTextFlags flags) => Item(ImGui.InputTextMultiline(label, ref input, maxLength, size, flags), "input", label);

	public static bool InputInt(string label, ref int value) => Item(ImGui.InputInt(FieldLabel(label, EditorLayout.NumberWidth(true, 1)), ref value), "input", label);

	public static bool InputInt(string label, ref int value, int step) => Item(ImGui.InputInt(FieldLabel(label, EditorLayout.NumberWidth(step != 0, 1)), ref value, step), "input", label);

	public static bool InputInt(string label, ref int value, int step, int stepFast) => Item(ImGui.InputInt(FieldLabel(label, EditorLayout.NumberWidth(step != 0, 1)), ref value, step, stepFast), "input", label);

	public static bool InputInt(string label, ref int value, int step, int stepFast, ImGuiInputTextFlags flags) => Item(ImGui.InputInt(FieldLabel(label, EditorLayout.NumberWidth(step != 0, 1)), ref value, step, stepFast, flags), "input", label);

	public static bool InputFloat(string label, ref float value) => Item(ImGui.InputFloat(FieldLabel(label, EditorLayout.NumberWidth(false, 1)), ref value), "input", label);

	public static bool InputFloat(string label, ref float value, float step) => Item(ImGui.InputFloat(FieldLabel(label, EditorLayout.NumberWidth(step != 0, 1)), ref value, step), "input", label);

	public static bool InputFloat(string label, ref float value, float step, float stepFast) => Item(ImGui.InputFloat(FieldLabel(label, EditorLayout.NumberWidth(step != 0, 1)), ref value, step, stepFast), "input", label);

	public static bool InputFloat(string label, ref float value, float step, float stepFast, string format) => Item(ImGui.InputFloat(FieldLabel(label, EditorLayout.NumberWidth(step != 0, 1)), ref value, step, stepFast, format), "input", label);

	public static bool InputFloat(string label, ref float value, float step, float stepFast, string format, ImGuiInputTextFlags flags) => Item(ImGui.InputFloat(FieldLabel(label, EditorLayout.NumberWidth(step != 0, 1)), ref value, step, stepFast, format, flags), "input", label);

	public static bool InputFloat2(string label, ref Vector2 value) => Item(ImGui.InputFloat2(FieldLabel(label, EditorLayout.NumberWidth(false, 2)), ref value), "input", label);

	public static bool InputFloat2(string label, ref Vector2 value, string format) => Item(ImGui.InputFloat2(FieldLabel(label, EditorLayout.NumberWidth(false, 2)), ref value, format), "input", label);

	public static bool InputFloat2(string label, ref Vector2 value, string format, ImGuiInputTextFlags flags) => Item(ImGui.InputFloat2(FieldLabel(label, EditorLayout.NumberWidth(false, 2)), ref value, format, flags), "input", label);

	public static bool InputFloat3(string label, ref Vector3 value) => Item(ImGui.InputFloat3(FieldLabel(label, EditorLayout.NumberWidth(false, 3)), ref value), "input", label);

	public static bool InputFloat3(string label, ref Vector3 value, string format) => Item(ImGui.InputFloat3(FieldLabel(label, EditorLayout.NumberWidth(false, 3)), ref value, format), "input", label);

	public static bool DragFloat(string label, ref float value) => Item(ImGui.DragFloat(FieldLabel(label, EditorLayout.NumberWidth(false, 1)), ref value), "drag", label);

	public static bool DragFloat(string label, ref float value, float speed) => Item(ImGui.DragFloat(FieldLabel(label, EditorLayout.NumberWidth(false, 1)), ref value, speed), "drag", label);

	public static bool DragFloat(string label, ref float value, float speed, float min) => Item(ImGui.DragFloat(FieldLabel(label, EditorLayout.NumberWidth(false, 1)), ref value, speed, min), "drag", label);

	public static bool DragFloat(string label, ref float value, float speed, float min, float max) => Item(ImGui.DragFloat(FieldLabel(label, EditorLayout.NumberWidth(false, 1)), ref value, speed, min, max), "drag", label);

	public static bool DragFloat(string label, ref float value, float speed, float min, float max, string format) => Item(ImGui.DragFloat(FieldLabel(label, EditorLayout.NumberWidth(false, 1)), ref value, speed, min, max, format), "drag", label);

	public static bool DragFloat(string label, ref float value, float speed, float min, float max, string format, ImGuiSliderFlags flags) => Item(ImGui.DragFloat(FieldLabel(label, EditorLayout.NumberWidth(false, 1)), ref value, speed, min, max, format, flags), "drag", label);

	public static bool DragFloat2(string label, ref Vector2 value) => Item(ImGui.DragFloat2(FieldLabel(label, EditorLayout.NumberWidth(false, 2)), ref value), "drag", label);

	public static bool DragFloat2(string label, ref Vector2 value, float speed) => Item(ImGui.DragFloat2(FieldLabel(label, EditorLayout.NumberWidth(false, 2)), ref value, speed), "drag", label);

	public static bool DragFloat2(string label, ref Vector2 value, float speed, float min) => Item(ImGui.DragFloat2(FieldLabel(label, EditorLayout.NumberWidth(false, 2)), ref value, speed, min), "drag", label);

	public static bool DragFloat2(string label, ref Vector2 value, float speed, float min, float max) => Item(ImGui.DragFloat2(FieldLabel(label, EditorLayout.NumberWidth(false, 2)), ref value, speed, min, max), "drag", label);

	public static bool DragFloat2(string label, ref Vector2 value, float speed, float min, float max, string format) => Item(ImGui.DragFloat2(FieldLabel(label, EditorLayout.NumberWidth(false, 2)), ref value, speed, min, max, format), "drag", label);

	public static bool DragFloat3(string label, ref Vector3 value) => Item(ImGui.DragFloat3(FieldLabel(label, EditorLayout.NumberWidth(false, 3)), ref value), "drag", label);

	public static bool DragFloat3(string label, ref Vector3 value, float speed) => Item(ImGui.DragFloat3(FieldLabel(label, EditorLayout.NumberWidth(false, 3)), ref value, speed), "drag", label);

	public static bool DragFloat3(string label, ref Vector3 value, float speed, float min, float max) => Item(ImGui.DragFloat3(FieldLabel(label, EditorLayout.NumberWidth(false, 3)), ref value, speed, min, max), "drag", label);

	public static bool DragFloat3(string label, ref Vector3 value, float speed, float min, float max, string format) => Item(ImGui.DragFloat3(FieldLabel(label, EditorLayout.NumberWidth(false, 3)), ref value, speed, min, max, format), "drag", label);

	public static bool DragInt(string label, ref int value) => Item(ImGui.DragInt(FieldLabel(label, EditorLayout.NumberWidth(false, 1)), ref value), "drag", label);

	public static bool DragInt(string label, ref int value, float speed) => Item(ImGui.DragInt(FieldLabel(label, EditorLayout.NumberWidth(false, 1)), ref value, speed), "drag", label);

	public static bool DragInt(string label, ref int value, float speed, int min) => Item(ImGui.DragInt(FieldLabel(label, EditorLayout.NumberWidth(false, 1)), ref value, speed, min), "drag", label);

	public static bool DragInt(string label, ref int value, float speed, int min, int max) => Item(ImGui.DragInt(FieldLabel(label, EditorLayout.NumberWidth(false, 1)), ref value, speed, min, max), "drag", label);

	public static bool DragInt(string label, ref int value, float speed, int min, int max, string format) => Item(ImGui.DragInt(FieldLabel(label, EditorLayout.NumberWidth(false, 1)), ref value, speed, min, max, format), "drag", label);

	public static bool SliderFloat(string label, ref float value, float min, float max) => Item(ImGui.SliderFloat(FieldLabel(label, EditorLayout.NumberWidth(false, 1)), ref value, min, max), "slider", label);

	public static bool SliderFloat(string label, ref float value, float min, float max, string format) => Item(ImGui.SliderFloat(FieldLabel(label, EditorLayout.NumberWidth(false, 1)), ref value, min, max, format), "slider", label);

	public static bool SliderFloat(string label, ref float value, float min, float max, string format, ImGuiSliderFlags flags) => Item(ImGui.SliderFloat(FieldLabel(label, EditorLayout.NumberWidth(false, 1)), ref value, min, max, format, flags), "slider", label);

	public static bool SliderFloat2(string label, ref Vector2 value, float min, float max) => Item(ImGui.SliderFloat2(FieldLabel(label, EditorLayout.NumberWidth(false, 2)), ref value, min, max), "slider", label);

	public static bool SliderFloat2(string label, ref Vector2 value, float min, float max, string format) => Item(ImGui.SliderFloat2(FieldLabel(label, EditorLayout.NumberWidth(false, 2)), ref value, min, max, format), "slider", label);

	public static bool SliderInt(string label, ref int value, int min, int max) => Item(ImGui.SliderInt(FieldLabel(label, EditorLayout.NumberWidth(false, 1)), ref value, min, max), "slider", label);

	public static bool SliderInt(string label, ref int value, int min, int max, string format) => Item(ImGui.SliderInt(FieldLabel(label, EditorLayout.NumberWidth(false, 1)), ref value, min, max, format), "slider", label);
	internal static bool CaptionSliderInt(string label, ref int value, int min, int max, string format) =>
		Item(ImGui.SliderInt("##" + label, ref value, min, max, format), "slider", label);

	public static bool Combo(string label, ref int current, string[] items, int count) => Item(ImGui.Combo(FieldLabel(label, ImGui.CalcTextSize(current >= 0 && current < items.Length ? items[current] : "").X + ImGui.GetFrameHeight() + ImGui.GetStyle().FramePadding.X * 2), ref current, items, count), "combo", label);

	public static bool Combo(string label, ref int current, string[] items, int count, int popupMaxHeight) => Item(ImGui.Combo(FieldLabel(label, ImGui.CalcTextSize(current >= 0 && current < items.Length ? items[current] : "").X + ImGui.GetFrameHeight() + ImGui.GetStyle().FramePadding.X * 2), ref current, items, count, popupMaxHeight), "combo", label);

	public static bool Combo(string label, ref int current, string itemsSeparatedByZeros) => Item(ImGui.Combo(FieldLabel(label, EditorLayout.NumberWidth(false, 1)), ref current, itemsSeparatedByZeros), "combo", label);

	public static bool BeginCombo(string label, string preview) => Item(ImGui.BeginCombo(FieldLabel(label, ImGui.CalcTextSize(preview ?? "").X + ImGui.GetFrameHeight() + ImGui.GetStyle().FramePadding.X * 2), preview), "combo", label);

	public static bool BeginCombo(string label, string preview, ImGuiComboFlags flags) => Item(ImGui.BeginCombo(FieldLabel(label, ImGui.CalcTextSize(preview ?? "").X + ImGui.GetFrameHeight() + ImGui.GetStyle().FramePadding.X * 2), preview, flags), "combo", label);

	public static bool ColorEdit3(string label, ref Vector3 color) => Item(ImGui.ColorEdit3(FieldLabel(label, EditorLayout.NumberWidth(false, 3)), ref color), "color", label);

	public static bool ColorEdit3(string label, ref Vector3 color, ImGuiColorEditFlags flags) => Item(ImGui.ColorEdit3(FieldLabel(label, EditorLayout.NumberWidth(false, 3)), ref color, flags), "color", label);

	public static bool ColorEdit4(string label, ref Vector4 color) => Item(ImGui.ColorEdit4(FieldLabel(label, EditorLayout.NumberWidth(false, 4)), ref color), "color", label);

	public static bool ColorEdit4(string label, ref Vector4 color, ImGuiColorEditFlags flags) => Item(ImGui.ColorEdit4(FieldLabel(label, EditorLayout.NumberWidth(false, 4)), ref color, flags), "color", label);

	private static bool Item(bool result, string kind, string label, bool enabled = true)
	{
		UiRegistry.Record(kind, label, enabled);
		return result;
	}

	/// <summary>Begin pushes even when it returns false because End is still owed.</summary>
	private static bool Window(bool open, string name)
	{
		UiRegistry.PushWindow("window", name, open);
		return open;
	}

	/// <summary>Popups push only when open because EndPopup is only owed then.</summary>
	private static bool Popup(bool open, string kind, string name)
	{
		if (open)
			UiRegistry.PushWindow(kind, name, true);
		return open;
	}

	private static bool Menu(bool open, string label, bool enabled)
	{
		UiRegistry.Record("menu", label, enabled);
		if (open)
			UiRegistry.PushMenu(label);
		return open;
	}
}
