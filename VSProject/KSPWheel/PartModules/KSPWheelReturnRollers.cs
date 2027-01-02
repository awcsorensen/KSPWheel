using System;
using System.Collections.Generic;
using UnityEngine;

namespace KSPWheel
{
    /// <summary>
    /// Adds resized copies of a wheel to a track.  Used for return rollers (small wheels that support the upper part of the belt), and to replace the sprockets if their size or model was changed.<para/>
    /// The rollers are copies of one of the default wheels, with a different diameter but the same width.  They are only visual, and rotate along with the wheel that they were copied from.<para/>
    /// Their position is set by the height of the top of the rollers.
    /// </summary>
    public class KSPWheelReturnRollers
    {
        public const string NAME = "KSPWheelReturnRoller";
        public const string SPROCKET_NAME = "KSPWheelSprocket";
        public const string END_WHEEL_NAME = "KSPWheelEndRoadWheel";

        /// <summary>
        /// If true, the wheel that is copied is not visible even if there are no copies of it.  Only used if the copies replace that wheel.
        /// </summary>
        public bool hideSource = false;

        private readonly KSPWheelModelCopies copies;
        private readonly bool replaceSource;

        private readonly Part part;
        private readonly Transform model;
        private readonly Transform source;//wheel that is copied
        private readonly Transform prefab;
        private readonly Transform parent;
        private readonly Transform prefabParent;
        private readonly Vector3 axis;//length axis of the track, in prefab world space
        private readonly Vector3 up;
        private readonly Vector3 center;//center of the track, in prefab world space
        private readonly Vector3 defaultScale;
        private readonly int axle;//index of the local axis that the wheel rotates around
        private readonly Quaternion defaultRotation;
        private readonly Vector3 localAxle;//in the local space of the parent
        private readonly Vector3 modelAxis;//in the local space of the model
        private readonly Vector3 modelUp;
        private readonly Vector3 spoke;//any direction perpendicular to the axle, in the local space of the wheel

        private readonly List<Transform> rollers = new List<Transform>();
        private readonly List<Transform> axles = new List<Transform>();//one for each of the rollers, or empty if not used
        private readonly Vector3 lateral;//direction of the axle, in prefab world space
        private bool useAxles = false;
        private float axleSize = 1f;
        private float axleOffset = 0f;
        private float size = 1f;
        private float angle = 0f;
        private float previousAngle;

        /// <summary>
        /// Default radius of the wheel that is copied
        /// </summary>
        public float radius { get; private set; }

        /// <summary>
        /// Default position of the center of the wheel that is copied; x is the distance from the center of the track along its length, y is the height
        /// </summary>
        public Vector2 defaultPosition { get { return new Vector2(Vector3.Dot(prefab.position - center, axis), Vector3.Dot(prefab.position - center, up)); } }

        public KSPWheelReturnRollers(Part part, Transform source, Transform prefab, Transform parent, Transform prefabParent, Vector3 axis, Vector3 up, Vector3 center, string name, bool replaceSource)
        {
            this.part = part;
            this.replaceSource = replaceSource;
            this.source = source;
            this.prefab = prefab;
            this.parent = parent;
            this.prefabParent = prefabParent;
            this.axis = axis;
            this.up = up;
            this.center = center;
            model = part.transform.FindRecursive("model");
            copies = new KSPWheelModelCopies(model, name);
            Transform prefabModel = part.partInfo.partPrefab.transform.FindRecursive("model");

            radius = KSPWheelRoadWheels.getMeshSize(prefabModel, prefab.name, axis) * 0.5f;
            if (radius <= 0f) { throw new InvalidOperationException("Could not find the size of the return roller mesh " + prefab.name); }

            lateral = Vector3.Cross(axis, up).normalized;
            Vector3 local = prefab.InverseTransformDirection(lateral);
            axle = 0;
            for (int i = 1; i < 3; i++) { if (Mathf.Abs(local[i]) > Mathf.Abs(local[axle])) { axle = i; } }
            Vector3 direction = Vector3.zero;
            direction[(axle + 1) % 3] = 1f;
            spoke = direction;

            defaultRotation = Quaternion.Inverse(prefabParent.rotation) * prefab.rotation;
            Vector3 scale = prefab.lossyScale;
            Vector3 parentScale = prefabParent.lossyScale;
            defaultScale = new Vector3(scale.x / parentScale.x, scale.y / parentScale.y, scale.z / parentScale.z);
            localAxle = prefabParent.InverseTransformDirection(lateral);
            modelAxis = prefabModel.InverseTransformDirection(axis);
            modelUp = prefabModel.InverseTransformDirection(up);
            previousAngle = getSourceAngle();
        }

        /// <summary>
        /// Adds a thinner copy of the wheel to each of the rollers, which is used as its axle.  apply() must be called afterwards.
        /// </summary>
        /// <param name="size">diameter compared to the roller; the width is the same as that of the roller</param>
        /// <param name="inside">any position on the side of the track that a positive offset moves the axles towards, in prefab world space</param>
        /// <param name="offset">distance to move the axles out of the side of the rollers</param>
        public void setAxles(bool enabled, float size, float offset, Vector3 inside)
        {
            useAxles = enabled;
            axleSize = size;
            axleOffset = offset * (Vector3.Dot(inside - prefab.position, lateral) < 0f ? -1f : 1f);
        }

        /// <summary>
        /// Update the position and size of the rollers
        /// </summary>
        /// <param name="positions">x is the distance from the center of the track along its length, y is the height of the top of the roller</param>
        /// <param name="size">diameter compared to the wheel that is copied</param>
        public void apply(Vector2[] positions, float size)
        {
            this.size = size;
            if (positions.Length != rollers.Count || axles.Count != (useAxles ? positions.Length : 0)) { createRollers(positions.Length); }
            Vector3 scale = defaultScale * size;
            scale[axle] = defaultScale[axle];//always keep the width
            for (int i = 0; i < positions.Length; i++)
            {
                //keep the position to the side of the wheel that is copied
                Vector3 position = prefab.position;
                position += axis * (positions[i].x - Vector3.Dot(position - center, axis));
                position += up * (positions[i].y - radius * size - Vector3.Dot(position - center, up));
                rollers[i].localPosition = prefabParent.InverseTransformPoint(position);
                rollers[i].localScale = scale;
                if (!useAxles) { continue; }
                axles[i].localPosition = prefabParent.InverseTransformPoint(position + lateral * axleOffset);
                Vector3 axleScale = scale * axleSize;
                axleScale[axle] = scale[axle];
                axles[i].localScale = axleScale;
            }
            updateRotation();
            if (replaceSource)//only hide the renderers, as other wheels may use the rotation of this wheel
            {
                foreach (Renderer renderer in source.GetComponentsInChildren<Renderer>(true)) { renderer.enabled = positions.Length == 0 && !hideSource; }
            }
        }

        /// <summary>
        /// Rotates the rollers.  Must be called every frame, after the wheels were updated.
        /// </summary>
        public void update()
        {
            float current = getSourceAngle();
            float delta = current - previousAngle;
            previousAngle = current;
            if (delta > 180f) { delta -= 360f; }
            if (delta < -180f) { delta += 360f; }
            if (rollers.Count == 0) { return; }
            angle = (angle + delta / size) % 360f;//same surface speed, so smaller wheels rotate faster
            updateRotation();
            copies.syncMaterials();
        }

        private void updateRotation()
        {
            Quaternion rotation = Quaternion.AngleAxis(angle, localAxle) * defaultRotation;
            foreach (Transform roller in rollers) { roller.localRotation = rotation; }
            foreach (Transform roller in axles) { roller.localRotation = rotation; }
        }

        /// <summary>
        /// Returns the current angle of the wheel around its axle, in degrees
        /// </summary>
        private float getSourceAngle()
        {
            Vector3 direction = model.InverseTransformDirection(source.TransformDirection(spoke));
            return Mathf.Atan2(Vector3.Dot(direction, modelUp), Vector3.Dot(direction, modelAxis)) * Mathf.Rad2Deg;
        }

        private void createRollers(int count)
        {
            copies.clear();
            rollers.Clear();
            axles.Clear();
            for (int i = 0; i < count; i++)
            {
                rollers.Add(copies.create(source, parent, i.ToString()));
                if (useAxles) { axles.Add(copies.create(source, parent, "Axle" + i)); }
            }
            part.ResetModelRenderersCache();
            part.ResetModelMeshRenderersCache();
        }

    }
}
