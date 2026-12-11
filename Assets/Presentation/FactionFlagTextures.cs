using System.Collections.Generic;
using UnityEngine;

namespace AncientWarfare.Presentation
{
    // Cached faction banners loaded from Assets/Resources/Flags. Rome, Gaul and Carthage use the
    // supplied reference art; Greece, Epirus and Seleucid use the generated flat-heraldry set.
    public static class FactionFlagTextures
    {
        private static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();

        public static Texture2D Get(string factionId)
        {
            if (string.IsNullOrEmpty(factionId)) return null;
            if (Cache.TryGetValue(factionId, out Texture2D cached)) return cached;
            Texture2D tex = Resources.Load<Texture2D>("Flags/" + factionId);
            Cache[factionId] = tex;
            return tex;
        }
    }
}
