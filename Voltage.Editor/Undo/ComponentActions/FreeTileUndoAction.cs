using System;
using System.Collections.Generic;
using Voltage.Editor.Undo.Core;
using FreeTile = Voltage.TilemapRenderer.FreeTile;

namespace Voltage.Editor.Undo.ComponentActions;

/// <summary>One undo step for a batch of free-tile edits, kept as the ordered list of inserts, removes and replacements that made it.</summary>
public class FreeTileUndoAction : EditorChangeTracker.IEditorAction
{
	public enum OpKind : byte
	{
		Insert,
		Remove,
		Replace,
	}

	/// <summary>One list edit at the index it had when it ran. Before is unused for an insert, After for a remove.</summary>
	public readonly struct Op
	{
		public readonly OpKind Kind;
		public readonly int Index;
		public readonly FreeTile Before;
		public readonly FreeTile After;

		public Op(OpKind kind, int index, FreeTile before, FreeTile after)
		{
			Kind = kind;
			Index = index;
			Before = before;
			After = after;
		}

		public static Op Insert(int index, FreeTile tile) => new(OpKind.Insert, index, default, tile);
		public static Op Remove(int index, FreeTile tile) => new(OpKind.Remove, index, tile, default);
		public static Op Replace(int index, FreeTile before, FreeTile after) => new(OpKind.Replace, index, before, after);
	}

	private readonly TilemapRenderer _map;
	private readonly Op[] _ops;
	private readonly string _description;
	private readonly Action<bool> _selectionChanged;

	public string Description => _description;

	public FreeTileUndoAction(TilemapRenderer map, List<Op> ops, string description, Action<bool> selectionChanged = null)
	{
		_map = map;
		_ops = ops.ToArray();
		_description = description;
		_selectionChanged = selectionChanged;
	}

	public void Undo()
	{
		if (_map == null)
			return;

		for (var i = _ops.Length - 1; i >= 0; i--)
			Revert(_map, _ops[i]);

		Finish(_map, _ops);
		_selectionChanged?.Invoke(false);
	}

	public void Redo()
	{
		if (_map == null)
			return;

		foreach (var op in _ops)
			Apply(_map, op);

		Finish(_map, _ops);
		_selectionChanged?.Invoke(true);
	}

	public static void Apply(TilemapRenderer map, in Op op)
	{
		switch (op.Kind)
		{
			case OpKind.Insert: map.InsertFreeTile(op.Index, op.After); break;
			case OpKind.Remove: map.RemoveFreeTileAt(op.Index); break;
			default: map.SetFreeTile(op.Index, op.After); break;
		}
	}

	public static void Revert(TilemapRenderer map, in Op op)
	{
		switch (op.Kind)
		{
			case OpKind.Insert: map.RemoveFreeTileAt(op.Index); break;
			case OpKind.Remove: map.InsertFreeTile(op.Index, op.Before); break;
			default: map.SetFreeTile(op.Index, op.Before); break;
		}
	}

	/// <summary>Rebuilds colliders after a collision change, as grid collision edits do, or when auto-build is on and a solid tile changed.</summary>
	public static void Finish(TilemapRenderer map, IReadOnlyList<Op> ops)
	{
		foreach (var op in ops)
		{
			var collisionEdit = op.Kind == OpKind.Replace && op.Before.Solid != op.After.Solid;
			if (collisionEdit || map.AutoBuildColliders && (op.Before.Solid || op.After.Solid))
			{
				map.RebuildColliders();
				return;
			}
		}
	}
}
