using System.Collections.Generic;
using UnityEngine;

namespace KSPWheel
{
    /// <summary>
    /// Creates visible copies of parts of a model, and keeps their materials the same as those of the originals.
    /// </summary>
    internal class KSPWheelModelCopies
    {
        private const float SYNC_TIME = 5f;//seconds after loading during which the materials may still change in flight

        private readonly Transform model;
        private readonly string prefix;
        private readonly List<Renderer> renderers = new List<Renderer>();
        private readonly List<Renderer> sourceRenderers = new List<Renderer>();
        private float syncTime = 0f;

        /// <param name="prefix">start of the name of all of the copies, must be different from that of any other copies in the same part</param>
        public KSPWheelModelCopies(Transform model, string prefix)
        {
            this.model = model;
            this.prefix = prefix;
        }

        /// <summary>
        /// Removes all copies, including any that were copied along with the part in the editor
        /// </summary>
        public void clear()
        {
            remove(model, prefix);
            renderers.Clear();
            sourceRenderers.Clear();
            syncTime = 0f;
        }

        public static void remove(Transform model, string prefix)
        {
            foreach (Transform transform in model.GetComponentsInChildren<Transform>(true))
            {
                if (transform != null && transform.name.StartsWith(prefix)) { UnityEngine.Object.DestroyImmediate(transform.gameObject); }
            }
        }

        public Transform create(Transform source, Transform parent, string suffix)
        {
            GameObject copy = UnityEngine.Object.Instantiate(source.gameObject);
            copy.name = prefix + suffix;
            copy.transform.SetParent(parent, false);
            Renderer[] copies = copy.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer renderer in copies) { renderer.enabled = true; }//the originals may be hidden
            renderers.AddRange(copies);
            sourceRenderers.AddRange(source.GetComponentsInChildren<Renderer>(true));
            return copy.transform;
        }

        /// <summary>
        /// Updates the materials of the copies, as texture and recolor mods only know about the originals.  Should be called every frame.
        /// </summary>
        public void syncMaterials()
        {
            if (!HighLogic.LoadedSceneIsEditor && syncTime >= SYNC_TIME) { return; }
            syncTime += Time.deltaTime;
            for (int i = 0; i < renderers.Count; i++)
            {
                if (renderers[i].sharedMaterial != sourceRenderers[i].sharedMaterial) { renderers[i].sharedMaterial = sourceRenderers[i].sharedMaterial; }
            }
        }
    }
}
