using System.Collections.Generic;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>Shared runtime URP Lit / Unlit materials by colour (VR buttons, phone, panels); one instance per colour.</summary>
    public static class RuntimeMaterials
    {
        static readonly Dictionary<(Color, bool), Material> s_Cache = new Dictionary<(Color, bool), Material>();
        static readonly int s_Base = Shader.PropertyToID("_BaseColor");
        static readonly int s_Emission = Shader.PropertyToID("_EmissionColor");

        public static Material Lit(Color c) => Get(c, false);
        public static Material Glow(Color c) => Get(c, true);

        static Material Get(Color c, bool glow)
        {
            if (s_Cache.TryGetValue((c, glow), out var m) && m != null) return m;
            var sh = Shader.Find(glow ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            m = new Material(sh) { name = (glow ? "VRGlow_" : "VRLit_") + ColorUtility.ToHtmlStringRGB(c), hideFlags = HideFlags.DontSave };
            m.SetColor(s_Base, c);
            m.color = c;
            if (!glow && m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.35f);
            if (glow) { m.EnableKeyword("_EMISSION"); m.SetColor(s_Emission, c); }
            s_Cache[(c, glow)] = m;
            return m;
        }
    }
}
