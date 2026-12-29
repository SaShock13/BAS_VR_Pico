using System.Collections.Generic;
using UnityEngine;

// A reversible color override. The owner suspends it while updating its normal appearance.
internal sealed class GeometryErrorTint
{
    private sealed class Entry
    {
        public Renderer Renderer;
        public MaterialPropertyBlock Whole = new();
        public MaterialPropertyBlock[] Slots;
    }

    private readonly List<Entry> _entries = new();
    private readonly MaterialPropertyBlock _red = new();
    private bool _visible;
    private bool _applied;

    public void Add(Renderer renderer)
    {
        _entries.RemoveAll(entry => entry.Renderer == null);
        var entry = new Entry { Renderer = renderer };
        entry.Slots = new MaterialPropertyBlock[renderer.sharedMaterials.Length];
        for (int i = 0; i < entry.Slots.Length; i++) entry.Slots[i] = new MaterialPropertyBlock();
        Suspend();
        _entries.Add(entry);
        Resume();
    }

    public void SetVisible(bool visible)
    {
        Suspend();
        _visible = visible;
        Resume();
    }

    public void Suspend()
    {
        if (!_applied) return;
        foreach (var entry in _entries)
        {
            if (entry.Renderer == null) continue;
            entry.Renderer.SetPropertyBlock(entry.Whole.isEmpty ? null : entry.Whole);
            for (int i = 0; i < entry.Slots.Length; i++)
                entry.Renderer.SetPropertyBlock(entry.Slots[i].isEmpty ? null : entry.Slots[i], i);
        }
        _applied = false;
    }

    public void Resume()
    {
        if (!_visible || _applied) return;
        _entries.RemoveAll(entry => entry.Renderer == null);
        foreach (var entry in _entries)
        {
            var renderer = entry.Renderer;
            renderer.GetPropertyBlock(entry.Whole);
            renderer.GetPropertyBlock(_red);
            Redden(renderer);
            for (int i = 0; i < entry.Slots.Length; i++)
            {
                renderer.GetPropertyBlock(entry.Slots[i], i);
                // Empty per-slot blocks inherit renderer-wide overrides.
                if (entry.Slots[i].isEmpty) renderer.GetPropertyBlock(_red);
                else renderer.GetPropertyBlock(_red, i);
                _red.SetColor(ShaderIds.BaseColor, Color.red);
                _red.SetColor("_Color", Color.red);
                renderer.SetPropertyBlock(_red, i);
            }
        }
        _applied = true;
    }

    private void Redden(Renderer renderer)
    {
        _red.SetColor(ShaderIds.BaseColor, Color.red);
        _red.SetColor("_Color", Color.red);
        renderer.SetPropertyBlock(_red);
    }
}
