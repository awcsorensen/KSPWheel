using System;
using System.Collections.Generic;
using UnityEngine;
using KSPWheel.PartModules;

namespace KSPWheel
{
    /// <summary>
    /// Changes the length of a track by changing the spacing of its wheels, without changing the size of the wheels.<para/>
    /// The road wheels can have their own spacing, in which case the length only affects the end wheels and the frame.<para/>
    /// Wheel colliders, track bones, suspension, wheel meshes, and struts are moved along the length of the track.
    /// The remaining static meshes and their colliders (e.g. the side frame) are stretched to match.<para/>
    /// All positions are calculated from the part prefab, so it can be applied repeatedly, and to cloned parts, without accumulating offsets.
    /// </summary>
    public class KSPWheelTrackLength
    {

        private class MovedTransform
        {
            public Transform transform;
            public KSPWheelSuspension suspension;//if not null, this module resets the position of the transform every frame
            public Vector3 axis;//length axis, in the local space of the parent transform
            public float position;//default position along the axis
            public float offset;//default distance from the center of the track along the axis
            public bool isRoadWheel;//if true, uses the road wheel spacing rather than the length
            public float axisScale;//converts distances along the length axis to the local space of the parent transform
            public float shift;//current distance that the road wheels are shifted along the axis, in local space
            public Vector3 up;//road wheels and end wheels only, vertical axis in the local space of the parent transform
            public float upPosition;//default position along the vertical axis
            public float upScale;
            public int end = -1;//index of the end wheel that this moves up and down with, or -1 if none
            private bool lowered = false;

            /// <param name="shift">distance to move the road wheels along the length axis</param>
            /// <param name="lower">distance to move the road wheels down</param>
            /// <param name="endHeights">distance to move the end wheels up</param>
            public void apply(float length, float spacing, float shift, float lower, float[] endHeights)
            {
                if (!isRoadWheel) { lower = end < 0 ? 0f : -endHeights[end]; }
                this.shift = isRoadWheel ? shift * axisScale : 0f;
                float target = position + offset * ((isRoadWheel ? spacing : length) - 1f) + this.shift;
                transform.localPosition = setPosition(transform.localPosition, axis, target);
                if (suspension != null) { suspension.defaultPos = setPosition(suspension.defaultPos, axis, target); }

                if ((!isRoadWheel && end < 0) || (lower == 0f && !lowered)) { return; }
                lowered = true;
                target = upPosition - lower * upScale;
                if (suspension != null)//keep the current movement of the suspension
                {
                    Vector3 previous = suspension.defaultPos;
                    suspension.defaultPos = setPosition(previous, up, target);
                    transform.localPosition += suspension.defaultPos - previous;
                }
                else
                {
                    transform.localPosition = setPosition(transform.localPosition, up, target);
                }
            }

            //only changes the position along one axis, so that suspension/etc is not affected
            private static Vector3 setPosition(Vector3 current, Vector3 axis, float target)
            {
                return current + axis * (target - Vector3.Dot(current, axis));
            }
        }

        private class StretchedMesh
        {
            public MeshFilter filter;//only one of filter or collider will be populated
            public MeshCollider collider;
            public Mesh source;
            public Mesh generated;
            public Vector3 axis;//length axis, in the local space of the mesh
            public float center;//center of the track along the axis

            public void apply(float length)
            {
                Mesh previous = generated;
                generated = length == 1f ? null : createMesh(length);
                Mesh mesh = generated == null ? source : generated;
                if (filter != null) { filter.sharedMesh = mesh; }
                if (collider != null) { collider.sharedMesh = mesh; }
                if (previous != null) { UnityEngine.Object.Destroy(previous); }
            }

            private Mesh createMesh(float length)
            {
                Mesh mesh = UnityEngine.Object.Instantiate(source);
                Vector3[] verts = source.vertices;
                for (int i = 0; i < verts.Length; i++)
                {
                    verts[i] += axis * ((Vector3.Dot(verts[i], axis) - center) * (length - 1f));
                }
                mesh.vertices = verts;
                Vector3[] normals = source.normals;
                for (int i = 0; i < normals.Length; i++)
                {
                    normals[i] = (normals[i] + axis * (Vector3.Dot(normals[i], axis) * (1f / length - 1f))).normalized;
                }
                mesh.normals = normals;
                Vector4[] tangents = source.tangents;
                for (int i = 0; i < tangents.Length; i++)
                {
                    Vector3 t = tangents[i];
                    t = (t + axis * (Vector3.Dot(t, axis) * (length - 1f))).normalized;
                    tangents[i] = new Vector4(t.x, t.y, t.z, tangents[i].w);
                }
                mesh.tangents = tangents;
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        private class StretchedBox
        {
            public BoxCollider collider;
            public Vector3 size;
            public Vector3 boxCenter;
            public int axis;//index of the local axis closest to the length axis
            public float center;

            public void apply(float length)
            {
                Vector3 s = size;
                Vector3 c = boxCenter;
                s[axis] *= length;
                c[axis] = center + (c[axis] - center) * length;
                collider.size = s;
                collider.center = c;
            }
        }

        private readonly Part part;
        private readonly Transform model;
        private readonly Transform prefabModel;
        private Vector3 axis;//length axis, in prefab world space
        private Vector3 center;//center of the track, in prefab world space
        private float span;//distance between the first and last wheels
        private float endRadius;//average radius of the first and last wheels
        private Vector3 localAxis;//length axis, in the local space of the part
        private Vector3 up;//direction that the suspension of the road wheels moves in, in prefab world space
        private float overlap;
        private float dropHeight;//average default height of the end wheels above the road wheels

        /// <summary>
        /// A wheel beyond the end of the road wheels, that they may not touch.  All distances are along the length axis.
        /// </summary>
        private struct EndWheel
        {
            public float offset;//default distance from the center of the track
            public float roadOffset;//default distance from the center of the track to the closest road wheel
            public float side;//1 or -1, end of the track along the length axis
            public float height;//default height above the road wheel
            public float touching;//distance between the centers of both wheels when they touch
            public float defaultDistance;//default distance between the centers of both wheels
            public float contact;//smallest distance between the centers of both wheels, in any direction

            public int index { get { return side > 0f ? 0 : 1; } }

            /// <summary>
            /// Minimum distance to the closest road wheel along the length axis
            /// </summary>
            public float getClearance(float lower, float[] endHeights, float[] endSizes)
            {
                float h = height + lower + endHeights[index];
                float distance = Mathf.Max(0f, contact + endSizes[index]);
                return Mathf.Sqrt(Mathf.Max(0f, distance * distance - h * h));
            }
        }

        private readonly List<EndWheel> endWheels = new List<EndWheel>();
        private readonly List<MovedTransform> moved = new List<MovedTransform>();
        private readonly List<StretchedMesh> meshes = new List<StretchedMesh>();
        private readonly List<StretchedBox> boxes = new List<StretchedBox>();
        private SkinnedMeshRenderer trackMesh;
        private SkinnedMeshRenderer trackMeshPrefab;
        private KSPWheelTrackBelt belt;//null if the belt is only moved by its bones
        private KSPWheelReturnRollers rollers;//null if not used
        private Vector3 frameCenter;//only used to find the side of the rollers that the frame is on
        private float rollerHeight;//height of the top of the return rollers
        private float rollerSize = 1f;
        private int rollerCount = 0;
        private float rollerSpacing = 1f;
        private float rollerOffset = 0f;
        private float rollerDrop = 0f;
        private float rollerSlope = 0f;
        private float rollerRise = 0f;//largest distance that a return roller is raised above its default height
        private readonly float[] endHeights = new float[] { 0f, 0f };//positive, negative end
        private readonly float[] endSizes = new float[] { 0f, 0f };//distance that the radius of the end wheels was increased
        private readonly float[] endScales = new float[] { 1f, 1f };
        private KSPWheelReturnRollers[] sprockets;//replace the end wheels if their size was changed; null if not supported
        private KSPWheelReturnRollers[] endRoadWheels;//copies of a road wheel that can be used in place of the end wheels; null if not supported
        private float endRoadWheelRadius;//radius at which these fit inside the belt, if the size of the end wheel was not changed
        private readonly bool[] useRoadWheel = new bool[] { false, false };
        private KSPWheelBase controller;
        private float[] defaultRadii;//of all of the wheel colliders, from the config
        private Bounds trackBounds;
        private Vector3 trackAxis;

        /// <summary>
        /// Length of the track belt compared to its default length.
        /// </summary>
        public float beltFactor { get; private set; }

        /// <param name="roadWheels">If not null, the spacing of the road wheels can be set independently of the length.</param>
        /// <param name="overlap">0-1, how far the road wheels can move into the end wheels, compared to the distance at which they touch.</param>
        public KSPWheelTrackLength(Part part, KSPWheelBase controller, int smrIndex, KSPWheelRoadWheels roadWheels = null, float overlap = 0f)
        {
            this.overlap = Mathf.Max(0f, Mathf.Min(1f, overlap));
            this.part = part;
            this.controller = controller;
            defaultRadii = Array.ConvertAll(controller.wheelData, m => m.wheelRadius);
            beltFactor = 1f;
            Part prefab = part.partInfo.partPrefab;
            //restrict everything to the model of this part; in the editor any attached parts are children of the part transform
            model = part.transform.FindRecursive("model");
            prefabModel = prefab.transform.FindRecursive("model");

            locateTrack(prefab, controller);

            //original and prefab transforms, in matching order
            List<Transform> transforms = new List<Transform>();
            List<Transform> prefabs = new List<Transform>();

            foreach (KSPWheelBase.KSPWheelData data in controller.wheelData)
            {
                if (data.isExtra) { continue; }
                add(transforms, prefabs, data.wheelColliderName, data.indexInDuplicates);
                add(transforms, prefabs, data.meshName, 0);
            }
            locateTrackMesh(transforms, prefabs, smrIndex);
            KSPWheelSuspension[] suspensions = part.GetComponents<KSPWheelSuspension>();
            foreach (KSPWheelSuspension suspension in suspensions)
            {
                add(transforms, prefabs, suspension.suspensionTransform);
            }
            foreach (KSPWheelRotation rotation in part.GetComponents<KSPWheelRotation>())
            {
                add(transforms, prefabs, rotation.wheelMeshName, controller.wheelData[rotation.wheelIndex].indexInDuplicates);
            }
            List<ConstraintData> constraints = new List<ConstraintData>();
            foreach (KSPWheelConstraints module in part.GetComponents<KSPWheelConstraints>())
            {
                constraints.AddRange(module.constraintData);
            }
            foreach (ConstraintData constraint in constraints)
            {
                add(transforms, prefabs, constraint.mover);
                add(transforms, prefabs, constraint.target);
            }

            List<Transform> roadTransforms = new List<Transform>();
            if (roadWheels != null)
            {
                foreach (KSPWheelSuspension suspension in roadWheels.getSuspensions())
                {
                    KSPWheelBase.KSPWheelData wheel = controller.wheelData[suspension.wheelIndex];
                    roadTransforms.Add(suspension.suspensionTransform);
                    roadTransforms.Add(model.FindChildren(wheel.wheelColliderName)[wheel.indexInDuplicates]);
                    if (!string.IsNullOrEmpty(wheel.meshName)) { roadTransforms.AddRange(model.FindChildren(wheel.meshName)); }
                }
                locateEndWheels(controller, roadWheels, transforms, prefabs);
            }

            for (int i = 0; i < transforms.Count; i++)
            {
                if (getMovedParent(transforms[i].parent, transforms) != null) { continue; }//will be moved along with its parent
                Transform reference = prefabs[i];
                bool isRoadWheel = roadTransforms.Contains(transforms[i]);
                //move the target of a strut the same distance as the strut itself, so that the strut does not change angle
                foreach (ConstraintData constraint in constraints)
                {
                    if (!constraint.isLook || constraint.target != transforms[i]) { continue; }
                    Transform moverParent = getMovedParent(constraint.mover, transforms);
                    if (moverParent != null)
                    {
                        reference = prefabs[transforms.IndexOf(moverParent)];
                        isRoadWheel = roadTransforms.Contains(moverParent);
                    }
                }
                MovedTransform data = new MovedTransform();
                data.transform = transforms[i];
                data.isRoadWheel = isRoadWheel;
                data.suspension = Array.Find(suspensions, m => m.suspensionTransform == data.transform);
                Transform prefabParent = prefabs[i].parent;
                data.axis = prefabParent.InverseTransformDirection(axis);
                data.position = Vector3.Dot(prefabs[i].localPosition, data.axis);
                float distance = Vector3.Dot(reference.position - center, axis);
                data.offset = Vector3.Dot(prefabParent.InverseTransformVector(axis * distance), data.axis);
                data.axisScale = Vector3.Dot(prefabParent.InverseTransformVector(axis), data.axis);
                if (!data.isRoadWheel)
                {
                    foreach (EndWheel wheel in endWheels)
                    {
                        if (Mathf.Abs(distance - wheel.offset * wheel.side) < wheel.contact * 0.5f) { data.end = wheel.index; }
                    }
                }
                if (data.isRoadWheel || data.end >= 0)
                {
                    data.up = prefabParent.InverseTransformDirection(up);
                    data.upPosition = Vector3.Dot(prefabs[i].localPosition, data.up);
                    data.upScale = Vector3.Dot(prefabParent.InverseTransformVector(up), data.up);
                }
                moved.Add(data);
            }
            locateStretchedMeshes(transforms);
            if (roadWheels != null && hasEndWheels && trackMesh != null)
            {
                try
                {
                    bool[] isRoadBone = Array.ConvertAll(trackMesh.bones, m => m != null && roadTransforms.Contains(m));
                    belt = new KSPWheelTrackBelt(trackMesh, trackMeshPrefab, isRoadBone, axis, up, center);
                }
                catch (Exception e)//not required, the belt will still follow the wheels
                {
                    MonoBehaviour.print("KSPWheel: Could not adjust the shape of the belt of part " + part.name + ": " + e);
                }
            }
        }

        /// <summary>
        /// Adds return rollers to the track.  Returns false if this is not possible for this track.
        /// </summary>
        /// <param name="meshName">name of the default road wheel that the rollers will be copied from</param>
        public bool setupRollers(string meshName)
        {
            KSPWheelModelCopies.remove(model, KSPWheelReturnRollers.NAME);
            if (belt == null) { return false; }
            Transform[] found = model.FindChildren(meshName);
            Transform prefab = found.Length == 0 ? null : getPrefabTransform(found[0]);
            if (prefab == null) { throw new InvalidOperationException("Could not find the return roller mesh: " + meshName); }
            MovedTransform road = moved.Find(m => m.isRoadWheel && m.suspension != null);
            if (road == null) { return false; }
            rollers = new KSPWheelReturnRollers(part, found[0], prefab, road.transform.parent, getPrefabTransform(road.transform.parent), axis, up, center, KSPWheelReturnRollers.NAME, false);
            rollerHeight = belt.getRollerHeight(rollers.radius);
            frameCenter = getFrameCenter();
            return true;
        }

        /// <summary>
        /// Sets the number, size, and position of the return rollers.  apply() must be called afterwards.
        /// </summary>
        /// <param name="spacing">distance between the rollers, compared to being evenly spaced between the end wheels</param>
        /// <param name="offset">-1 to 1, moves the rollers along the track, as a portion of the available space</param>
        /// <param name="drop">distance to lower the rollers and the upper part of the belt</param>
        /// <param name="angle">angle of the row of rollers in degrees, positive raises the end in the direction of the length axis</param>
        public void setRollers(int count, float size, float spacing = 1f, float offset = 0f, float drop = 0f, float angle = 0f)
        {
            rollerCount = count;
            rollerSize = size;
            rollerSpacing = spacing;
            rollerOffset = offset;
            rollerDrop = drop * part.rescaleFactor;
            rollerSlope = count > 1 ? Mathf.Tan(Mathf.Clamp(angle, -80f, 80f) * Mathf.Deg2Rad) : 0f;
        }

        /// <summary>
        /// Sets the axles of the return rollers.  apply() must be called afterwards.
        /// </summary>
        /// <param name="size">diameter compared to the rollers</param>
        /// <param name="offset">distance to move the axles out of the side of the rollers, towards the frame if positive</param>
        public void setAxles(bool enabled, float size, float offset)
        {
            if (rollers != null) { rollers.setAxles(enabled, size, offset * part.rescaleFactor, frameCenter); }
        }

        /// <summary>
        /// Average position of the meshes that are not wheels, struts, or the belt, in prefab world space
        /// </summary>
        private Vector3 getFrameCenter()
        {
            Vector3 total = Vector3.zero;
            int count = 0;
            foreach (StretchedMesh data in meshes)
            {
                if (data.filter == null) { continue; }
                Transform prefab = getPrefabTransform(data.filter.transform);
                foreach (Vector3 vertex in data.source.vertices) { total += prefab.TransformPoint(vertex); count++; }
            }
            return count == 0 ? part.partInfo.partPrefab.transform.position : total * (1f / count);
        }

        /// <summary>
        /// Returns the largest spacing of the return rollers that keeps them between the end wheels
        /// </summary>
        public float getMaxRollerSpacing(float length, int count)
        {
            float distance = getRollerDistance(length, count);
            return distance <= 0f ? float.MaxValue : Mathf.Max(1f, getMaxRollerDistance(length) / distance);
        }

        /// <summary>
        /// Default distance from the center of the track to the first or last return roller
        /// </summary>
        private float getRollerDistance(float length, int count)
        {
            return span * length * 0.5f * (count - 1f) / (count + 1f);
        }

        /// <summary>
        /// Largest distance from the center of the track at which a return roller can still support the belt
        /// </summary>
        private float getMaxRollerDistance(float length)
        {
            return Mathf.Max(0f, span * length * 0.5f - endRadius - Mathf.Max(0f, Mathf.Max(endSizes[0], endSizes[1])));
        }

        /// <summary>
        /// Must be called every frame, after the wheels were updated
        /// </summary>
        public void update()
        {
            if (rollers != null) { rollers.update(); }
            if (sprockets != null) { foreach (KSPWheelReturnRollers sprocket in sprockets) { sprocket.update(); } }
            if (endRoadWheels != null) { foreach (KSPWheelReturnRollers wheel in endRoadWheels) { wheel.update(); } }
        }

        private void updateRollers(float length)
        {
            if (rollers == null) { return; }
            float last = getRollerDistance(length, rollerCount) * rollerSpacing;
            float shift = Mathf.Max(0f, getMaxRollerDistance(length) - last) * rollerOffset;
            Vector2[] positions = new Vector2[rollerCount];
            float[] distances = new float[rollerCount];
            for (int i = 0; i < rollerCount; i++)
            {
                distances[i] = shift + (rollerCount == 1 ? 0f : last * (2f * i / (rollerCount - 1f) - 1f));
                positions[i] = new Vector2(distances[i], rollerHeight - rollerDrop + (distances[i] - shift) * rollerSlope);
            }
            rollers.apply(positions, rollerSize);
            rollerRise = rollerCount > 0 ? Mathf.Abs(last * rollerSlope) - rollerDrop : 0f;
            belt.setRollers(distances, rollerDrop, rollers.radius * rollerSize, rollers.radius, rollerSlope);
        }

        /// <summary>
        /// Default placement of a transform along the length of the track, in the local space of its parent
        /// </summary>
        public struct Placement
        {
            public Vector3 axis;
            public float center;
            public float offset;

            /// <summary>
            /// Returns the position between this and another placement (with the same parent), at the specified track length
            /// </summary>
            public float getPosition(Placement other, float percent, float length)
            {
                return center + Mathf.Lerp(offset, other.offset, percent) * length;
            }

            public Vector3 setPosition(Vector3 current, float position)
            {
                return current + axis * (position - Vector3.Dot(current, axis));
            }
        }

        public Placement getPlacement(Transform transform)
        {
            MovedTransform data = moved.Find(m => m.transform == transform);
            if (data == null) { throw new InvalidOperationException("Transform is not part of the track: " + transform); }
            Placement placement = new Placement();
            placement.axis = data.axis;
            placement.center = data.position - data.offset + data.shift;
            placement.offset = data.offset;
            return placement;
        }

        /// <summary>
        /// Finds the visible end wheels, so that their size can be changed.  Returns false if this is not possible for this track.
        /// </summary>
        public bool setupSprockets()
        {
            KSPWheelModelCopies.remove(model, KSPWheelReturnRollers.SPROCKET_NAME);
            if (belt == null || !hasEndWheels) { return false; }
            KSPWheelReturnRollers[] result = new KSPWheelReturnRollers[2];
            for (int i = 0; i < 2; i++)
            {
                MovedTransform wheel = moved.Find(m => m.end == i && m.transform.GetComponent<MeshFilter>() != null);
                if (wheel == null) { return false; }
                Transform parent = wheel.transform.parent;
                result[i] = new KSPWheelReturnRollers(part, wheel.transform, getPrefabTransform(wheel.transform), parent, getPrefabTransform(parent), axis, up, center, KSPWheelReturnRollers.SPROCKET_NAME + (i == 0 ? "A" : "B"), true);
            }
            sprockets = result;
            return true;
        }

        /// <summary>
        /// Allows the end wheels to be replaced by copies of a road wheel.  Returns false if this is not possible for this track.  setupSprockets() must be called first.
        /// </summary>
        /// <param name="meshName">name of the default road wheel that will be copied</param>
        public bool setupEndRoadWheels(string meshName)
        {
            KSPWheelModelCopies.remove(model, KSPWheelReturnRollers.END_WHEEL_NAME);
            if (sprockets == null || string.IsNullOrEmpty(meshName)) { return false; }
            Transform[] found = model.FindChildren(meshName);
            Transform prefab = found.Length == 0 ? null : getPrefabTransform(found[0]);
            if (prefab == null) { throw new InvalidOperationException("Could not find the road wheel mesh: " + meshName); }
            MovedTransform road = moved.Find(m => m.isRoadWheel && m.suspension != null);
            if (road == null) { return false; }
            KSPWheelReturnRollers[] result = new KSPWheelReturnRollers[2];
            for (int i = 0; i < 2; i++)
            {
                result[i] = new KSPWheelReturnRollers(part, found[0], prefab, road.transform.parent, getPrefabTransform(road.transform.parent), axis, up, center, KSPWheelReturnRollers.END_WHEEL_NAME + (i == 0 ? "A" : "B"), false);
            }
            endRoadWheelRadius = belt.getEndWheelRadius(result[0].radius);
            endRoadWheels = result;
            return true;
        }

        /// <summary>
        /// Sets the distance that the end wheels are raised above their default height, and their diameter compared to the default.  apply() must be called afterwards.
        /// The first value of each array is for the end wheel in the direction of the length axis, see getDirection()
        /// </summary>
        /// <param name="roadWheels">if true, that end wheel uses the model of a road wheel; see setupEndRoadWheels()</param>
        public void setEndWheels(float[] heights, float[] scales, bool[] roadWheels = null)
        {
            for (int i = 0; i < 2; i++)
            {
                useRoadWheel[i] = roadWheels != null && roadWheels[i] && endRoadWheels != null;
                endHeights[i] = heights[i] * part.rescaleFactor;
                endScales[i] = sprockets == null ? 1f : scales[i];
                endSizes[i] = sprockets == null ? 0f : sprockets[i].radius * (endScales[i] - 1f);
            }
            if (belt != null) { belt.setEndWheels(endHeights, endSizes); }
        }

        /// <summary>
        /// Updates the size of the end wheels and their colliders
        /// </summary>
        private void updateSprockets(float length)
        {
            if (sprockets == null) { return; }
            for (int i = 0; i < 2; i++)
            {
                Vector2 position = sprockets[i].defaultPosition;
                if (endRoadWheels != null)
                {
                    float radius = Mathf.Max(0.01f, endRoadWheelRadius + endSizes[i]);
                    Vector2[] wheel = useRoadWheel[i] ? new Vector2[] { new Vector2(position.x * length, position.y + endHeights[i] + radius) } : new Vector2[0];
                    endRoadWheels[i].apply(wheel, radius / endRoadWheels[i].radius);
                }
                sprockets[i].hideSource = useRoadWheel[i];
                Vector2[] positions = new Vector2[endScales[i] == 1f || useRoadWheel[i] ? 0 : 1];
                if (positions.Length > 0)
                {
                    positions[0] = new Vector2(position.x * length, position.y + endHeights[i] + sprockets[i].radius * endScales[i]);
                }
                sprockets[i].apply(positions, endScales[i]);
            }
            for (int i = 0; i < defaultRadii.Length; i++)
            {
                KSPWheelBase.KSPWheelData wheel = controller.wheelData[i];
                MovedTransform data = wheel.isExtra ? null : moved.Find(m => m.end >= 0 && m.transform == model.FindChildren(wheel.wheelColliderName)[wheel.indexInDuplicates]);
                if (data != null) { wheel.setRadius(Mathf.Max(0.01f, defaultRadii[i] + endSizes[data.end] / part.rescaleFactor), part.rescaleFactor * controller.scale); }
            }
        }

        /// <summary>
        /// Changes how far the road wheels can move into the end wheels, see the constructor.  apply() must be called afterwards.
        /// </summary>
        public void setOverlap(float newOverlap)
        {
            overlap = Mathf.Clamp01(newOverlap);
            for (int i = 0; i < endWheels.Count; i++)
            {
                EndWheel wheel = endWheels[i];
                wheel.contact = Mathf.Min(wheel.touching * (1f - overlap), wheel.defaultDistance);
                endWheels[i] = wheel;
            }
        }

        /// <summary>
        /// Returns the largest spacing of the road wheels that keeps them clear of the wheels at the ends of the track
        /// </summary>
        public float getMaxSpacing(float length, float drop)
        {
            float max = float.MaxValue;
            foreach (EndWheel data in endWheels) { max = Mathf.Min(max, (data.offset * length - data.getClearance(getLowerDistance(drop), endHeights, endSizes)) / data.roadOffset); }
            return max;
        }

        /// <summary>
        /// Returns the distance that the road wheels are moved along the length axis.
        /// </summary>
        /// <param name="amount">-1 to 1, as a portion of the space between the road wheels and the end wheels</param>
        private float getShift(float length, float spacing, float lower, float amount)
        {
            foreach (EndWheel data in endWheels)
            {
                if (data.side * amount <= 0) { continue; }
                return amount * Mathf.Max(0f, data.offset * length - data.getClearance(lower, endHeights, endSizes) - data.roadOffset * spacing);
            }
            return 0f;
        }

        /// <summary>
        /// Returns the distance to move the road wheels down.
        /// </summary>
        /// <param name="drop">Height of the end wheels above the road wheels, compared to the default</param>
        private float getLowerDistance(float drop)
        {
            return dropHeight * (drop - 1f);
        }

        /// <summary>
        /// True if there is a wheel beyond each end of the row of road wheels, so that the position of the road wheels can be changed.
        /// </summary>
        public bool hasEndWheels { get { return endWheels.Count == 2; } }

        /// <summary>
        /// Current direction of the length axis, in world space.  A positive shift moves the road wheels in this direction.
        /// </summary>
        public Vector3 getDirection()
        {
            return part.transform.TransformDirection(localAxis);
        }

        /// <summary>
        /// Set the length of the track, and the distance between its first and last road wheels, as a multiple of their defaults.
        /// The spacing should be the same as the length if the track was created without road wheels.
        /// </summary>
        /// <param name="drop">Height of the end wheels above the road wheels, compared to the default</param>
        /// <param name="shift">-1 to 1, moves the road wheels along the track, as a portion of the available space</param>
        public void apply(float length, float spacing, float drop = 1f, float shift = 0f)
        {
            float lower = getLowerDistance(drop);
            shift = getShift(length, spacing, lower, shift);
            foreach (MovedTransform data in moved) { data.apply(length, spacing, shift, lower, endHeights); }
            foreach (StretchedMesh data in meshes) { data.apply(length); }
            foreach (StretchedBox data in boxes) { data.apply(length); }
            updateSprockets(length);
            updateRollers(length);
            if (trackMesh != null)
            {
                Bounds bounds = trackBounds;
                Vector3 size = bounds.size;
                bounds.Expand(new Vector3(Mathf.Abs(trackAxis.x) * size.x, Mathf.Abs(trackAxis.y) * size.y, Mathf.Abs(trackAxis.z) * size.z) * Mathf.Max(0f, length - 1f));
                bounds.Expand(Mathf.Max(Mathf.Max(0f, Mathf.Max(lower, rollerRise)), Mathf.Max(Mathf.Abs(endHeights[0]) + Mathf.Max(0f, endSizes[0]), Mathf.Abs(endHeights[1]) + Mathf.Max(0f, endSizes[1]))) * 2f);
                trackMesh.localBounds = bounds;//otherwise the track may disappear when only its ends are on screen
            }
            float ends = Mathf.PI * endRadius;
            beltFactor = (span * length + ends) / (span + ends);
            if (hasEndWheels && (length != spacing || lower != 0f || shift != 0f))//the lower part of the track is not a scaled version of the default
            {
                beltFactor = (span * length + getLowerLength(length, spacing, lower, shift) + ends * 2f) / (span + getLowerLength(1f, 1f, 0f, 0f) + ends * 2f);
            }
            if (belt != null) { beltFactor = belt.apply(length, spacing, shift, lower); }
        }

        /// <summary>
        /// Approximate length of the lower part of the track, along the road wheels and up to the wheels at the ends
        /// </summary>
        private float getLowerLength(float length, float spacing, float lower, float shift)
        {
            float result = 0f;
            foreach (EndWheel data in endWheels)
            {
                float slope = data.offset * length - data.roadOffset * spacing - data.side * shift;
                float height = data.height + lower + endHeights[data.index];
                result += data.roadOffset * spacing + Mathf.Sqrt(slope * slope + height * height);
            }
            return result;
        }

        /// <summary>
        /// Finds the wheels beyond the first and last road wheels, which limit the spacing of the road wheels
        /// </summary>
        private void locateEndWheels(KSPWheelBase controller, KSPWheelRoadWheels roadWheels, List<Transform> transforms, List<Transform> prefabs)
        {
            List<KSPWheelSuspension> suspensions = roadWheels.getSuspensions();
            foreach (KSPWheelSuspension suspension in new KSPWheelSuspension[] { suspensions[0], suspensions[suspensions.Count - 1] })
            {
                Transform road = getPrefabTransform(suspension.suspensionTransform);
                up = road.TransformDirection(suspension.suspensionAxis).normalized;
                float roadOffset = Vector3.Dot(road.position - center, axis);
                EndWheel result = new EndWheel();
                for (int i = 0; i < controller.wheelData.Length; i++)
                {
                    KSPWheelBase.KSPWheelData wheel = controller.wheelData[i];
                    if (wheel.isExtra || suspensions.Exists(m => m.wheelIndex == i)) { continue; }
                    Transform collider = prefabModel.FindChildren(wheel.wheelColliderName)[wheel.indexInDuplicates];
                    float offset = Vector3.Dot(collider.position - center, axis);
                    if (offset * roadOffset <= 0 || Mathf.Abs(offset) <= Mathf.Max(Mathf.Abs(roadOffset), result.offset)) { continue; }

                    //colliders may be higher than the visible wheel, so use the closest track bone, if there is one
                    float radius = wheel.wheelRadius * part.rescaleFactor;
                    Transform visible = collider;
                    float closest = radius * 0.5f;
                    if (trackMesh != null)
                    {
                        foreach (Transform bone in trackMesh.bones)
                        {
                            int index = bone == null ? -1 : transforms.IndexOf(bone);
                            if (index < 0) { continue; }
                            float distance = Mathf.Abs(Vector3.Dot(prefabs[index].position - collider.position, axis));
                            if (distance < closest) { closest = distance; visible = prefabs[index]; }
                        }
                    }
                    float size = KSPWheelRoadWheels.getMeshSize(prefabModel, wheel.meshName, axis);
                    if (size > 0) { radius = size * 0.5f; }

                    result.offset = Mathf.Abs(offset);
                    result.roadOffset = Mathf.Abs(roadOffset);
                    result.side = Mathf.Sign(offset);
                    result.height = Vector3.Dot(visible.position - road.position, up);
                    float gap = result.offset - result.roadOffset;
                    result.touching = radius + roadWheels.radius * part.rescaleFactor;
                    result.defaultDistance = Mathf.Sqrt(gap * gap + result.height * result.height);
                    result.contact = Mathf.Min(result.touching * (1f - overlap), result.defaultDistance);//always allow the default positions
                }
                if (result.offset > 0) { endWheels.Add(result); }
            }
            if (!hasEndWheels) { endWheels.Clear(); }
            foreach (EndWheel data in endWheels) { dropHeight += data.height / endWheels.Count; }
        }

        /// <summary>
        /// Remove the generated meshes.  Should be called when the part is destroyed.
        /// </summary>
        public void destroy()
        {
            if (belt != null) { belt.destroy(); }
            foreach (StretchedMesh data in meshes)
            {
                if (data.generated != null) { UnityEngine.Object.Destroy(data.generated); }
            }
        }

        /// <summary>
        /// Finds the axis, center, and length of the track from the positions of the wheel colliders
        /// </summary>
        private void locateTrack(Part prefab, KSPWheelBase controller)
        {
            int len = controller.wheelData.Length;
            while (len > 0 && controller.wheelData[len - 1].isExtra) { len--; }//additional road wheels are always last, and do not exist in the prefab
            Vector3[] positions = new Vector3[len];
            for (int i = 0; i < len; i++)
            {
                positions[i] = prefabModel.FindChildren(controller.wheelData[i].wheelColliderName)[controller.wheelData[i].indexInDuplicates].position;
            }
            int first = 0, last = 0;
            float max = 0f;
            for (int i = 0; i < len; i++)
            {
                for (int k = i + 1; k < len; k++)
                {
                    float dist = (positions[i] - positions[k]).magnitude;
                    if (dist > max) { max = dist; first = i; last = k; }
                }
            }
            if (max <= 0f) { throw new InvalidOperationException("Track must have at least two wheels to adjust its length."); }
            //use the closest axis of the part, as the end wheels may be at different heights
            Vector3 local = prefab.transform.InverseTransformDirection(positions[last] - positions[first]);
            Vector3 snapped = Vector3.zero;
            int index = getLargestAxis(local);
            snapped[index] = Mathf.Sign(local[index]);
            localAxis = snapped;
            axis = prefab.transform.TransformDirection(snapped).normalized;
            center = (positions[first] + positions[last]) * 0.5f;
            span = Mathf.Abs(Vector3.Dot(positions[last] - positions[first], axis));
            endRadius = (controller.wheelData[first].wheelRadius + controller.wheelData[last].wheelRadius) * 0.5f * part.rescaleFactor;
        }

        private void locateTrackMesh(List<Transform> transforms, List<Transform> prefabs, int smrIndex)
        {
            SkinnedMeshRenderer[] renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            SkinnedMeshRenderer[] prefabRenderers = prefabModel.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (smrIndex >= renderers.Length || smrIndex >= prefabRenderers.Length) { return; }
            trackMesh = renderers[smrIndex];
            trackMeshPrefab = prefabRenderers[smrIndex];
            trackBounds = prefabRenderers[smrIndex].localBounds;
            Transform space = prefabRenderers[smrIndex].rootBone == null ? prefabRenderers[smrIndex].transform : prefabRenderers[smrIndex].rootBone;
            trackAxis = space.InverseTransformDirection(axis);
            Transform[] bones = trackMesh.bones;
            foreach (Transform bone in bones)
            {
                if (bone == null) { continue; }
                //skip any root bone, as it would move everything else with it
                if (Array.Exists(bones, m => m != null && m != bone && m.IsChildOf(bone))) { continue; }
                add(transforms, prefabs, bone);
            }
        }

        private void locateStretchedMeshes(List<Transform> transforms)
        {
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                Transform prefab = getStaticPrefab(filter.transform, transforms);
                MeshFilter prefabFilter = prefab == null ? null : prefab.GetComponent<MeshFilter>();
                if (prefabFilter == null) { continue; }
                StretchedMesh data = createStretchedMesh(prefab, prefabFilter.sharedMesh);
                if (data != null) { data.filter = filter; meshes.Add(data); }
            }
            foreach (MeshCollider collider in model.GetComponentsInChildren<MeshCollider>(true))
            {
                Transform prefab = getStaticPrefab(collider.transform, transforms);
                MeshCollider prefabCollider = prefab == null ? null : prefab.GetComponent<MeshCollider>();
                if (prefabCollider == null) { continue; }
                StretchedMesh data = createStretchedMesh(prefab, prefabCollider.sharedMesh);
                if (data != null) { data.collider = collider; meshes.Add(data); }
            }
            foreach (BoxCollider collider in model.GetComponentsInChildren<BoxCollider>(true))
            {
                Transform prefab = getStaticPrefab(collider.transform, transforms);
                BoxCollider prefabCollider = prefab == null ? null : prefab.GetComponent<BoxCollider>();
                if (prefabCollider == null) { continue; }
                StretchedBox data = new StretchedBox();
                data.collider = collider;
                data.size = prefabCollider.size;
                data.boxCenter = prefabCollider.center;
                data.axis = getLargestAxis(prefab.InverseTransformDirection(axis));
                data.center = prefab.InverseTransformPoint(center)[data.axis];
                boxes.Add(data);
            }
        }

        private StretchedMesh createStretchedMesh(Transform prefab, Mesh source)
        {
            if (source == null) { return null; }
            if (!source.isReadable)
            {
                MonoBehaviour.print("KSPWheel: Cannot adjust the length of mesh " + source.name + " on part " + part.name + ", as it is not readable.");
                return null;
            }
            StretchedMesh data = new StretchedMesh();
            data.source = source;
            data.axis = prefab.InverseTransformDirection(axis);
            data.center = Vector3.Dot(prefab.InverseTransformPoint(center), data.axis);
            return data;
        }

        /// <summary>
        /// Returns the prefab version of the input transform, or null if the transform will be moved rather than stretched
        /// </summary>
        private Transform getStaticPrefab(Transform transform, List<Transform> transforms)
        {
            return getMovedParent(transform, transforms) != null ? null : getPrefabTransform(transform);
        }

        /// <summary>
        /// Returns the closest transform that will be moved, starting from and including the input transform
        /// </summary>
        private Transform getMovedParent(Transform transform, List<Transform> transforms)
        {
            Transform result = null;
            while (transform != null && transform != model)
            {
                if (transforms.Contains(transform)) { result = transform; }//keep looking, only the topmost is actually moved
                transform = transform.parent;
            }
            return result;
        }

        private void add(List<Transform> transforms, List<Transform> prefabs, string name, int index)
        {
            if (string.IsNullOrEmpty(name)) { return; }
            Transform[] found = model.FindChildren(name);
            if (index < found.Length) { add(transforms, prefabs, found[index]); }
        }

        private void add(List<Transform> transforms, List<Transform> prefabs, Transform transform)
        {
            if (transform == null || transforms.Contains(transform)) { return; }
            Transform prefab = getPrefabTransform(transform);
            if (prefab == null) { return; }
            transforms.Add(transform);
            prefabs.Add(prefab);
        }

        /// <summary>
        /// Finds the transform with the same path in the part prefab.  Will be null for transforms that were created after the part was loaded.
        /// </summary>
        private Transform getPrefabTransform(Transform transform)
        {
            if (transform == model) { return prefabModel; }
            if (transform == null || transform.parent == null) { return null; }
            Transform prefabParent = getPrefabTransform(transform.parent);
            if (prefabParent == null) { return null; }
            int index = 0;//index among siblings with the same name
            foreach (Transform sibling in transform.parent)
            {
                if (sibling == transform) { break; }
                if (sibling.name == transform.name) { index++; }
            }
            foreach (Transform child in prefabParent)
            {
                if (child.name == transform.name && index-- == 0) { return child; }
            }
            return null;
        }

        private static int getLargestAxis(Vector3 vector)
        {
            float x = Mathf.Abs(vector.x), y = Mathf.Abs(vector.y), z = Mathf.Abs(vector.z);
            return x >= y && x >= z ? 0 : y >= z ? 1 : 2;
        }

    }
}
