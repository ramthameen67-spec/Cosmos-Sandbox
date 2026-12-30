using System.Collections.Generic;
using UnityEngine;

namespace Cosmos.Runtime
{
    /// <summary>Loads the custom shaders from Resources (so builds include them), with a visible fallback if one fails.</summary>
    public static class Materials
    {
        static readonly Dictionary<string, Shader> Cache = new Dictionary<string, Shader>();

        /// <summary>True if the shader exists and runs on this device (so optional effects can skip themselves).</summary>
        public static bool Available(string file)
        {
            Shader s = Resources.Load<Shader>("CosmosShaders/" + file);
            return s != null && s.isSupported;
        }

        public static Material Create(string file)
        {
            Shader s;
            if (!Cache.TryGetValue(file, out s))
            {
                s = Resources.Load<Shader>("CosmosShaders/" + file);
                if (s == null || !s.isSupported)
                {
                    Debug.LogError("Cosmos: shader " + file + " is missing or failed to compile; using a plain fallback.");
                    s = Shader.Find("Unlit/Texture");
                    if (s == null) s = Shader.Find("Sprites/Default");
                }
                Cache[file] = s;
            }
            return new Material(s);
        }
    }
}
