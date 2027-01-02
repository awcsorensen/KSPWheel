using System;
using System.Collections.Generic;
using UnityEngine;

namespace KSPWheel
{
    /// <summary>
    /// Rebuilds the belt of a track after its wheels were moved.<para/>
    /// The original mesh is only blended correctly between the wheels while they are close to their default positions; otherwise the sections between the end wheels (sprockets) and road wheels are bent, and the links are stretched unevenly.
    /// This finds the path of the belt around the wheels, and moves all of the vertices from the default path to the new one.<para/>
    /// All calculations are done in the space of the part prefab, in two dimensions: x is the distance from the center of the track along its length, y is the height.
    /// </summary>
    public class KSPWheelTrackBelt
    {

        /// <summary>
        /// Lower part of the outer surface of the belt.  Starts at the top of the end wheel at the positive end, and continues around it, along the road wheels, and to the top of the other end wheel.
        /// Angles are measured from straight down towards the end of the track.
        /// </summary>
        private class LowerPath
        {
            public enum SectionType { END_WHEEL, RAMP, ROAD_WHEEL, BOTTOM }

            public class Section
            {
                public SectionType type;
                public float side;
                public float start;//distance along the path
                public float length;
                public Vector2 first;//start for straight sections, center for others
                public Vector2 last;
                public float radius;//zero for straight sections
                public float firstAngle;
                public float lastAngle;
            }

            public readonly List<Section> sections = new List<Section>();
            public float length = 0f;

            /// <param name="topAngles">angles at which the belt leaves the end wheels towards the upper part</param>
            public LowerPath(Vector2[] ends, Vector2[] roads, float[] endRadii, float roadRadius, float[] topAngles)
            {
                float a0 = getRampAngle(ends[0], roads[0], endRadii[0], roadRadius, 1f);
                float a1 = getRampAngle(ends[1], roads[1], endRadii[1], roadRadius, -1f);
                addArc(SectionType.END_WHEEL, ends[0], endRadii[0], Mathf.Max(a0, topAngles[0]), a0, 1f);
                addLine(SectionType.RAMP, getPoint(ends[0], endRadii[0], a0, 1f), getPoint(roads[0], roadRadius, Mathf.Max(0f, a0), 1f), a0, 1f);
                addArc(SectionType.ROAD_WHEEL, roads[0], roadRadius, Mathf.Max(0f, a0), 0f, 1f);
                addLine(SectionType.BOTTOM, getPoint(roads[0], roadRadius, 0f, 1f), getPoint(roads[1], roadRadius, 0f, -1f), 0f, 1f);
                addArc(SectionType.ROAD_WHEEL, roads[1], roadRadius, 0f, Mathf.Max(0f, a1), -1f);
                addLine(SectionType.RAMP, getPoint(roads[1], roadRadius, Mathf.Max(0f, a1), -1f), getPoint(ends[1], endRadii[1], a1, -1f), a1, -1f);
                addArc(SectionType.END_WHEEL, ends[1], endRadii[1], a1, Mathf.Max(a1, topAngles[1]), -1f);
            }

            /// <summary>
            /// Returns the angle of the line that touches the outside of both wheels.  Negative if the end wheel is lower than the road wheel; the line then continues to the lowest point of the road wheel.
            /// </summary>
            private static float getRampAngle(Vector2 end, Vector2 road, float endRadius, float roadRadius, float side)
            {
                float x = (end.x - road.x) * side;
                float y = end.y - road.y;
                float distance = Mathf.Max(0.0001f, Mathf.Sqrt(x * x + y * y));
                float angle = Mathf.Atan2(y, x) + Mathf.Asin(Mathf.Clamp((roadRadius - endRadius) / distance, -1f, 1f));
                if (angle < 0f && roadRadius > 0f) { return getRampAngle(end, road - new Vector2(0f, roadRadius), endRadius, 0f, side); }
                return Mathf.Clamp(angle, -1.3f, Mathf.PI);
            }

            private static Vector2 getNormal(float angle, float side)
            {
                return new Vector2(Mathf.Sin(angle) * side, -Mathf.Cos(angle));
            }

            private static Vector2 getPoint(Vector2 center, float radius, float angle, float side)
            {
                return center + getNormal(angle, side) * radius;
            }

            private void addArc(SectionType type, Vector2 center, float radius, float firstAngle, float lastAngle, float side)
            {
                Section section = new Section();
                section.type = type;
                section.first = section.last = center;
                section.radius = radius;
                section.firstAngle = firstAngle;
                section.lastAngle = lastAngle;
                add(section, Mathf.Abs(lastAngle - firstAngle) * radius, side);
            }

            private void addLine(SectionType type, Vector2 first, Vector2 last, float angle, float side)
            {
                Section section = new Section();
                section.type = type;
                section.first = first;
                section.last = last;
                section.firstAngle = section.lastAngle = angle;
                add(section, (last - first).magnitude, side);
            }

            private void add(Section section, float sectionLength, float side)
            {
                section.side = side;
                section.start = length;
                section.length = sectionLength;
                length += sectionLength;
                sections.Add(section);
            }

            /// <summary>
            /// Finds the position and outward direction at the input distance along the path.
            /// </summary>
            /// <param name="percent">position inside of the returned section, 0-1</param>
            public Section getPosition(float distance, out Vector2 position, out Vector2 normal, out float percent)
            {
                int index = 0;
                while (index < sections.Count - 1 && distance >= sections[index + 1].start) { index++; }
                Section section = sections[index];
                percent = section.length <= 0f ? 0f : Mathf.Clamp01((distance - section.start) / section.length);
                getPosition(section, percent, out position, out normal);
                return section;
            }

            private static void getPosition(Section section, float percent, out Vector2 position, out Vector2 normal)
            {
                normal = getNormal(section.firstAngle + (section.lastAngle - section.firstAngle) * percent, section.side);
                position = section.first + (section.last - section.first) * percent + normal * section.radius;
            }

            /// <summary>
            /// Finds the closest position on the path.  Returns its distance along the path.
            /// </summary>
            /// <param name="offset">x is the offset along the path (only used if the point is not directly above it), y is the offset outwards</param>
            public float project(Vector2 point, out Vector2 offset)
            {
                float result = 0f;
                float closest = float.MaxValue;
                offset = Vector2.zero;
                foreach (Section section in sections)
                {
                    float percent = 0f;
                    if (section.radius > 0f)
                    {
                        Vector2 local = point - section.first;
                        float angle = Mathf.Atan2(local.x * section.side, -local.y);
                        if (angle < 0f && section.type == SectionType.END_WHEEL) { angle += Mathf.PI * 2f; }
                        float range = section.lastAngle - section.firstAngle;
                        if (range != 0f) { percent = Mathf.Clamp01((angle - section.firstAngle) / range); }
                    }
                    else if (section.length > 0f)
                    {
                        Vector2 line = section.last - section.first;
                        percent = Mathf.Clamp01(Vector2.Dot(point - section.first, line) / Vector2.Dot(line, line));
                    }
                    Vector2 position, normal;
                    getPosition(section, percent, out position, out normal);
                    float distance = (point - position).magnitude;
                    if (distance >= closest - 0.000001f) { continue; }
                    closest = distance;
                    result = section.start + percent * section.length;
                    offset = new Vector2(Vector2.Dot(point - position, new Vector2(-normal.y, normal.x)), Vector2.Dot(point - position, normal));
                }
                return result;
            }
        }

        private struct Vertex
        {
            public Vector2 position;//default position
            public bool isTop;
            public float distance;//along the default lower path
            public Vector2 offset;//from the default lower path
            public Vector2 normal;//of the default lower path
        }

        private const float ROLLER_SAG = 0.015f;//sag of the belt between two return rollers, compared to their distance

        private readonly SkinnedMeshRenderer renderer;
        private readonly Mesh source;
        private Mesh generated;

        private readonly Vector3 axis;
        private readonly Vector3 up;
        private readonly Matrix4x4 toWorld;
        private readonly Matrix4x4 toMesh;
        private readonly Vector3[] worldVertices;
        private readonly Vector3[] sourceNormals;
        private readonly Vector4[] sourceTangents;
        private readonly Vertex[] vertices;

        private readonly Vector2[] bones;//default positions
        private readonly List<int> roadBones = new List<int>();//sorted from the positive to the negative end
        private readonly int[] endBones = new int[2];//positive, negative
        private readonly float endRadius;
        private readonly float roadRadius;
        private readonly LowerPath defaultPath;
        private readonly float halfLength;
        private float[] rollers = new float[0];//distance of the return rollers from the center of the track, sorted from the negative to the positive end
        private float rollerDrop = 0f;//distance that the belt is lowered by the return rollers
        private float rollerSlope = 0f;//change in height of the return rollers along the length axis; zero if they are level
        private float rollerRadius = 0f;//outer radius of the belt around the first and last return rollers
        private float[] endHeights = new float[] { 0f, 0f };//distance that the end wheels were raised.  All of these arrays are in order of the positive end, negative end
        private float[] endSizes = new float[] { 0f, 0f };//distance that the radius of the end wheels was increased
        private float[] topAngles = new float[] { Mathf.PI, Mathf.PI };//angle at which the belt leaves the end wheels
        private Vector2[] topEnds;//ends of the upper part of the belt
        private Vector2[] topLine;//ends of a line that touches both end wheels
        private Vector2[] supports;//highest point of the wheels that support the belt; return rollers if there are any, otherwise the first and last road wheels
        private float supportRadius;//outer radius of the belt around the supports
        private bool[] isTight = new bool[2];//true if the support is higher than the end wheel, so that the belt is straight between them.  Otherwise it hangs down.
        private float[] topPath;//distance along the upper part of the belt, at evenly spaced positions between the end wheels
        private readonly float[] topProfile;//height of the upper part of the belt
        private readonly float[] topInfluence;//how much the height of the upper part of the belt depends on the road wheels

        /// <param name="isRoadBone">for each of the bones, true if it moves with the road wheels</param>
        public KSPWheelTrackBelt(SkinnedMeshRenderer renderer, SkinnedMeshRenderer prefab, bool[] isRoadBone, Vector3 axis, Vector3 up, Vector3 center)
        {
            this.renderer = renderer;
            this.axis = axis;
            this.up = up;
            source = prefab.sharedMesh;
            if (source == null || !source.isReadable) { throw new InvalidOperationException("Track mesh is not readable."); }

            Transform[] transforms = prefab.bones;
            Matrix4x4[] bindposes = source.bindposes;
            BoneWeight[] weights = source.boneWeights;
            Vector3[] meshVertices = source.vertices;
            if (weights.Length != meshVertices.Length || bindposes.Length != transforms.Length || transforms.Length == 0) { throw new InvalidOperationException("Track mesh has no valid bones."); }

            //the prefab is in its default pose, so all of the bones should have the same result
            toWorld = transforms[0].localToWorldMatrix * bindposes[0];
            toMesh = toWorld.inverse;
            worldVertices = new Vector3[meshVertices.Length];
            for (int i = 0; i < worldVertices.Length; i++) { worldVertices[i] = toWorld.MultiplyPoint3x4(meshVertices[i]); }
            for (int i = 1; i < transforms.Length; i++)
            {
                Matrix4x4 other = transforms[i].localToWorldMatrix * bindposes[i];
                for (int k = 0; k < meshVertices.Length; k += Mathf.Max(1, meshVertices.Length / 8))
                {
                    if ((other.MultiplyPoint3x4(meshVertices[k]) - worldVertices[k]).magnitude > 0.01f) { throw new InvalidOperationException("Track mesh is not in its default pose."); }
                }
            }
            sourceNormals = source.normals;
            sourceTangents = source.tangents;

            bones = new Vector2[transforms.Length];
            endBones[0] = endBones[1] = -1;
            for (int i = 0; i < bones.Length; i++)
            {
                Vector3 position = transforms[i].position - center;
                bones[i] = new Vector2(Vector3.Dot(position, axis), Vector3.Dot(position, up));
                if (isRoadBone[i]) { roadBones.Add(i); continue; }
                if (endBones[0] < 0 || bones[i].x > bones[endBones[0]].x) { endBones[0] = i; }
                if (endBones[1] < 0 || bones[i].x < bones[endBones[1]].x) { endBones[1] = i; }
            }
            roadBones.Sort((a, b) => bones[b].x.CompareTo(bones[a].x));
            if (roadBones.Count < 2 || endBones[0] < 0 || bones[endBones[0]].x <= bones[roadBones[0]].x || bones[endBones[1]].x >= bones[roadBones[roadBones.Count - 1]].x)
            {
                throw new InvalidOperationException("Track must have an end wheel on both sides of the road wheels.");
            }

            //size of the belt around the wheels
            vertices = new Vertex[worldVertices.Length];
            float right = float.MinValue, bottom = float.MaxValue;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 position = worldVertices[i] - center;
                vertices[i].position = new Vector2(Vector3.Dot(position, axis), Vector3.Dot(position, up));
                right = Mathf.Max(right, vertices[i].position.x);
                bottom = Mathf.Min(bottom, vertices[i].position.y);
            }
            endRadius = right - bones[endBones[0]].x;
            roadRadius = bones[roadBones[0]].y - bottom;
            if (endRadius <= 0f || roadRadius <= 0f) { throw new InvalidOperationException("Track mesh does not surround its wheels."); }
            halfLength = (bones[endBones[0]].x - bones[endBones[1]].x) * 0.5f;
            defaultPath = createPath(bones);
            locateVertices();

            float[] influence = new float[vertices.Length];
            for (int i = 0; i < influence.Length; i++)
            {
                BoneWeight weight = weights[i];
                if (isRoadBone[weight.boneIndex0]) { influence[i] += weight.weight0; }
                if (isRoadBone[weight.boneIndex1]) { influence[i] += weight.weight1; }
                if (isRoadBone[weight.boneIndex2]) { influence[i] += weight.weight2; }
                if (isRoadBone[weight.boneIndex3]) { influence[i] += weight.weight3; }
            }
            topProfile = getTopCurve(i => vertices[i].position.y, true);
            topInfluence = getTopCurve(i => influence[i], false);
        }

        private LowerPath createPath(Vector2[] positions)
        {
            Vector2[] ends = new Vector2[] { positions[endBones[0]], positions[endBones[1]] };
            Vector2[] roads = new Vector2[] { positions[roadBones[0]], positions[roadBones[roadBones.Count - 1]] };
            return new LowerPath(ends, roads, new float[] { endRadius + endSizes[0], endRadius + endSizes[1] }, roadRadius, topAngles);
        }

        /// <summary>
        /// Finds out which vertices are part of the upper part of the belt (between the end wheels), and the position of the others along the lower path
        /// </summary>
        private void locateVertices()
        {
            const int count = 40;
            float[] upper = new float[count];
            float[] lower = new float[count];
            for (int i = 0; i < count; i++) { upper[i] = float.MinValue; lower[i] = float.MaxValue; }
            float endHeight = Mathf.Min(bones[endBones[0]].y, bones[endBones[1]].y);
            for (int i = 0; i < vertices.Length; i++)
            {
                int index = getColumn(vertices[i].position.x, count);
                if (index >= 0) { upper[index] = Mathf.Max(upper[index], vertices[i].position.y); }
            }
            for (int i = 0; i <= 1000; i++)
            {
                Vector2 position, normal;
                float percent;
                defaultPath.getPosition(defaultPath.length * i * 0.001f, out position, out normal, out percent);
                int index = getColumn(position.x, count);
                if (index >= 0 && position.y < endHeight) { lower[index] = Mathf.Min(lower[index], position.y); }
            }
            for (int i = 0; i < count; i++)
            {
                if (upper[i] == float.MinValue || lower[i] == float.MaxValue) { throw new InvalidOperationException("Track mesh is not a closed belt."); }
            }
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector2 position = vertices[i].position;
                int index = getColumn(position.x, count);
                vertices[i].isTop = index >= 0 && position.y > (upper[index] + lower[index]) * 0.5f;
                if (vertices[i].isTop) { continue; }
                Vector2 pathPosition;
                float percent;
                vertices[i].distance = defaultPath.project(position, out vertices[i].offset);
                defaultPath.getPosition(vertices[i].distance, out pathPosition, out vertices[i].normal, out percent);
            }
        }

        /// <summary>
        /// Returns the index of a vertical slice between the end wheels, or -1 if the position is beyond the end wheels
        /// </summary>
        private int getColumn(float x, int count)
        {
            float percent = (x - bones[endBones[1]].x) / (halfLength * 2f);
            return percent <= 0f || percent >= 1f ? -1 : (int)(percent * count);
        }

        /// <summary>
        /// Fits a smooth, symmetric curve (a + b*x^2 + c*x^4, x = 1 at the end wheels) to the upper part of the belt
        /// </summary>
        private float[] getTopCurve(Func<int, float> getValue, bool highestOnly)
        {
            const int count = 24;
            int[] highest = new int[count];
            for (int i = 0; i < count; i++) { highest[i] = -1; }
            double[,] m = new double[3, 4];
            Action<int> addPoint = i =>
            {
                double x = getTopPercent(vertices[i].position.x, halfLength, halfLength, 0f);
                double[] terms = new double[] { 1d, x * x, x * x * x * x };
                for (int r = 0; r < 3; r++)
                {
                    for (int c = 0; c < 3; c++) { m[r, c] += terms[r] * terms[c]; }
                    m[r, 3] += terms[r] * getValue(i);
                }
            };
            for (int i = 0; i < vertices.Length; i++)
            {
                if (!vertices[i].isTop) { continue; }
                if (!highestOnly) { addPoint(i); continue; }
                int index = Mathf.Min(count - 1, (int)(getTopPercent(vertices[i].position.x, halfLength, halfLength, 0f) * count));
                if (highest[index] < 0 || vertices[i].position.y > vertices[highest[index]].position.y) { highest[index] = i; }
            }
            if (highestOnly)
            {
                for (int i = 0; i < count; i++)
                {
                    if (highest[i] < 0) { continue; }
                    //there may be no vertices of the outer surface in this section, only ones from the inside of the belt
                    float height = vertices[highest[i]].position.y + endRadius * 0.1f;
                    if (i > 0 && highest[i - 1] >= 0 && vertices[highest[i - 1]].position.y > height) { continue; }
                    if (i < count - 1 && highest[i + 1] >= 0 && vertices[highest[i + 1]].position.y > height) { continue; }
                    addPoint(highest[i]);
                }
            }
            for (int p = 0; p < 3; p++)
            {
                if (Math.Abs(m[p, p]) < 1e-9) { throw new InvalidOperationException("Could not find the upper part of the track."); }
                for (int r = 0; r < 3; r++)
                {
                    if (r == p) { continue; }
                    double factor = m[r, p] / m[p, p];
                    for (int c = p; c < 4; c++) { m[r, c] -= factor * m[p, c]; }
                }
            }
            return new float[] { (float)(m[0, 3] / m[0, 0]), (float)(m[1, 3] / m[1, 1]), (float)(m[2, 3] / m[2, 2]) };
        }

        private static float getCurve(float[] curve, float percent)
        {
            float x = percent * percent;
            return curve[0] + curve[1] * x + curve[2] * x * x;
        }

        /// <summary>
        /// Returns 0 at the lowest point of the upper part of the belt, and 1 at both ends
        /// </summary>
        private static float getTopPercent(float x, float positiveEnd, float negativeEnd, float lowest)
        {
            float range = x > lowest ? positiveEnd - lowest : negativeEnd + lowest;
            return Mathf.Clamp01(Mathf.Abs(x - lowest) / Mathf.Max(0.0001f, range));
        }

        private float getTopInfluence(float percent)
        {
            float x = percent * percent * percent * percent;
            return Mathf.Clamp01(getCurve(topInfluence, percent)) * (1f - x * x);
        }

        /// <summary>
        /// Returns the height of the inside of the belt above the end wheels, where it is supported by the return rollers
        /// </summary>
        /// <param name="wheelRadius">radius of the visible road wheels, used to find the thickness of the belt</param>
        public float getRollerHeight(float wheelRadius)
        {
            return getCurve(topProfile, 1f) - Mathf.Max(0f, roadRadius - wheelRadius);
        }

        /// <summary>
        /// Returns the radius that a road wheel needs to have to fit inside the belt in place of an end wheel
        /// </summary>
        /// <param name="wheelRadius">radius of the visible road wheels, used to find the thickness of the belt</param>
        public float getEndWheelRadius(float wheelRadius)
        {
            return Mathf.Max(endRadius * 0.5f, endRadius - Mathf.Max(0f, roadRadius - wheelRadius));
        }

        /// <summary>
        /// Sets the return rollers that support the upper part of the belt.  apply() must be called afterwards.  If there are none, the belt uses its default shape.
        /// </summary>
        /// <param name="positions">distance from the center of the track, sorted from the negative to the positive end</param>
        /// <param name="drop">distance that the rollers are lowered from the height of the end wheels</param>
        /// <param name="radius">radius of the rollers</param>
        /// <param name="wheelRadius">radius of the visible road wheels, used to find the thickness of the belt</param>
        /// <param name="slope">change in height along the length axis.  The drop is measured at the center of the row.</param>
        public void setRollers(float[] positions, float drop, float radius, float wheelRadius, float slope)
        {
            rollerSlope = positions.Length > 1 ? slope : 0f;
            rollers = positions;
            rollerDrop = drop;
            rollerRadius = Mathf.Max(radius + Mathf.Max(0f, roadRadius - wheelRadius), roadRadius * 0.5f);//the inside of the belt would fold if this is too small
        }

        /// <summary>
        /// Sets the distance that the end wheels were raised, and that their radius was increased.  apply() must be called afterwards.
        /// </summary>
        public void setEndWheels(float[] heights, float[] sizes)
        {
            for (int i = 0; i < 2; i++)
            {
                endHeights[i] = heights[i];
                endSizes[i] = Mathf.Max(sizes[i], roadRadius * 0.4f - endRadius);//the inside of the belt would fold if it is too small
            }
        }

        /// <summary>
        /// True if the upper part of the belt can not use its default shape
        /// </summary>
        private bool hasCustomTop { get { return rollers.Length > 0 || endHeights[0] != 0f || endHeights[1] != 0f || endSizes[0] != 0f || endSizes[1] != 0f; } }

        /// <summary>
        /// Finds the ends of the upper part of the belt, and what supports it
        /// </summary>
        private void updateTop(Vector2[] positions, float end, float shift, float lower)
        {
            float top = getCurve(topProfile, 1f);
            topAngles[0] = topAngles[1] = Mathf.PI;
            isTight[0] = isTight[1] = false;
            topEnds = new Vector2[] { new Vector2(end, top + endHeights[0] + endSizes[0]), new Vector2(-end, top + endHeights[1] + endSizes[1]) };
            if (!hasCustomTop) { return; }
            if (rollers.Length > 0)
            {
                float rise = (rollers[rollers.Length - 1] - rollers[0]) * 0.5f * rollerSlope;
                supports = new Vector2[] { new Vector2(rollers[rollers.Length - 1], top - rollerDrop + rise), new Vector2(rollers[0], top - rollerDrop - rise) };
                supportRadius = rollerRadius;
                for (int i = 0; i < 2; i++)
                {
                    //straight if the end wheel is below the line through the rollers
                    float slope = i == 0 ? rollerSlope : -rollerSlope;
                    isTight[i] = supports[i].y + slope * Mathf.Abs(topEnds[i].x - supports[i].x) > topEnds[i].y + 0.00001f;
                }
            }
            else
            {
                Vector2 first = positions[roadBones[0]];
                Vector2 last = positions[roadBones[roadBones.Count - 1]];
                supports = new Vector2[] { new Vector2(first.x, first.y + roadRadius), new Vector2(last.x, last.y + roadRadius) };
                supportRadius = roadRadius;
                float[] heights = new float[] { topEnds[0].y, topEnds[1].y };
                for (int i = 0; i < 2; i++)
                {
                    int other = 1 - i;
                    setTopEnd(i, end, new Vector2(positions[endBones[other]].x, positions[endBones[other]].y), top - bones[endBones[other]].y + endSizes[other]);
                }
                topLine = new Vector2[] { topEnds[0], topEnds[1] };
                for (int i = 0; i < 2; i++) { isTight[i] = heights[i] < supports[i].y && getHangingHeight(supports[i].x, end, shift, lower) < supports[i].y; }
            }
            for (int i = 0; i < 2; i++)
            {
                if (isTight[i]) { setTopEnd(i, end, new Vector2(supports[i].x, supports[i].y - supportRadius), supportRadius); }
            }
        }

        /// <summary>
        /// Finds the position where the belt leaves an end wheel, if it continues in a straight line to another wheel
        /// </summary>
        private void setTopEnd(int index, float end, Vector2 wheel, float wheelRadius)
        {
            float side = index == 0 ? 1f : -1f;
            float height = bones[endBones[index]].y + endHeights[index];
            float radius = getCurve(topProfile, 1f) - bones[endBones[index]].y + endSizes[index];
            float x = end - wheel.x * side;
            float y = height - wheel.y;
            float distance = Mathf.Max(0.0001f, Mathf.Sqrt(x * x + y * y));
            float angle = Mathf.Atan2(y, x) + Mathf.PI - Mathf.Asin(Mathf.Clamp((wheelRadius - radius) / distance, -1f, 1f));
            topAngles[index] = Mathf.Clamp(angle, 1.75f, Mathf.PI * 2f - 1.75f);//must not be vertical
            topEnds[index] = new Vector2((end + Mathf.Sin(topAngles[index]) * radius) * side, height - Mathf.Cos(topAngles[index]) * radius);
        }

        /// <summary>
        /// Updates the belt for new positions of the wheels.  Inputs are the same as for the wheels, see KSPWheelTrackLength.  Returns the length of the belt compared to the default.
        /// </summary>
        public float apply(float length, float spacing, float shift, float lower)
        {
            Mesh previous = generated;
            generated = null;
            float factor = 1f;
            if (length != 1f || spacing != 1f || shift != 0f || lower != 0f || hasCustomTop)
            {
                generated = createMesh(length, spacing, shift, lower, out factor);
                renderer.quality = SkinQuality.Bone4;
            }
            renderer.sharedMesh = generated == null ? source : generated;
            if (previous != null) { UnityEngine.Object.Destroy(previous); }
            return factor;
        }

        public void destroy()
        {
            if (generated != null) { UnityEngine.Object.Destroy(generated); }
        }

        private Mesh createMesh(float length, float spacing, float shift, float lower, out float factor)
        {
            Vector2[] positions = new Vector2[bones.Length];
            for (int i = 0; i < bones.Length; i++) { positions[i] = new Vector2(bones[i].x * length, bones[i].y); }
            foreach (int i in roadBones) { positions[i] = new Vector2(bones[i].x * spacing + shift, bones[i].y - lower); }
            for (int i = 0; i < 2; i++) { positions[endBones[i]].y += endHeights[i]; }

            updateTop(positions, halfLength * length, shift, lower);
            LowerPath path = createPath(positions);
            float scale = path.length / defaultPath.length;
            float topLength = halfLength * length * 2f;
            if (hasCustomTop) { topLength = createTopPath(halfLength * length, shift, lower); }
            factor = (path.length + topLength) / (defaultPath.length + halfLength * 2f);

            Vector3[] newVertices = new Vector3[vertices.Length];
            Vector3[] normals = new Vector3[sourceNormals.Length];
            Vector4[] tangents = new Vector4[sourceTangents.Length];
            BoneWeight[] weights = new BoneWeight[vertices.Length];
            float[] boneWeights = new float[bones.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vertex vertex = vertices[i];
                Array.Clear(boneWeights, 0, boneWeights.Length);
                Vector2 position;
                float sin, cos;//rotation of the belt compared to the default
                if (vertex.isTop)
                {
                    position = getTopPosition(vertex, length, shift, lower, boneWeights, positions, out sin, out cos);
                }
                else
                {
                    Vector2 normal;
                    float percent;
                    LowerPath.Section section = path.getPosition(vertex.distance * scale, out position, out normal, out percent);
                    position += normal * vertex.offset.y + new Vector2(-normal.y, normal.x) * vertex.offset.x;
                    cos = Vector2.Dot(vertex.normal, normal);
                    sin = vertex.normal.x * normal.y - vertex.normal.y * normal.x;
                    addLowerWeights(section, percent, position.x, boneWeights, positions);
                }
                weights[i] = getBoneWeight(boneWeights);

                //the bones will move the vertex, so remove that movement from the mesh
                Vector2 movement = position - vertex.position;
                for (int k = 0; k < bones.Length; k++)
                {
                    if (boneWeights[k] > 0f) { movement -= (positions[k] - bones[k]) * boneWeights[k]; }
                }
                newVertices[i] = toMesh.MultiplyPoint3x4(worldVertices[i] + axis * movement.x + up * movement.y);
                if (i < normals.Length) { normals[i] = rotate(sourceNormals[i], sin, cos); }
                if (i < tangents.Length)
                {
                    Vector3 tangent = rotate(new Vector3(sourceTangents[i].x, sourceTangents[i].y, sourceTangents[i].z), sin, cos);
                    tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, sourceTangents[i].w);
                }
            }

            Mesh mesh = UnityEngine.Object.Instantiate(source);
            mesh.vertices = newVertices;
            mesh.normals = normals;
            mesh.tangents = tangents;
            mesh.boneWeights = weights;
            mesh.RecalculateBounds();
            return mesh;
        }

        private Vector2 getTopPosition(Vertex vertex, float length, float shift, float lower, float[] boneWeights, Vector2[] positions, out float sin, out float cos)
        {
            float end = halfLength * length;
            float x = vertex.position.x * length;
            float offset = vertex.position.y - getTopHeight(vertex.position.x, halfLength, 0f, 0f);//from the outer surface of the belt
            if (hasCustomTop) { x = getTopPathPosition(x, end); }
            Vector2 result = new Vector2(x, getNewTopHeight(x, end, shift, lower) + offset);

            const float step = 0.01f;
            float slope = (getNewTopHeight(x + step, end, shift, lower) - getNewTopHeight(x - step, end, shift, lower)) / (step * 2f);
            float defaultSlope = (getTopHeight(vertex.position.x + step, halfLength, 0f, 0f) - getTopHeight(vertex.position.x - step, halfLength, 0f, 0f)) / (step * 2f);
            float angle = Mathf.Atan2(slope, 1f) - Mathf.Atan2(defaultSlope, 1f);
            sin = Mathf.Sin(angle);
            cos = Mathf.Cos(angle);
            if (hasCustomTop)//may be steep, so keep the thickness of the belt
            {
                Vector2 normal = new Vector2(-slope, 1f) * (1f / Mathf.Sqrt(1f + slope * slope));
                result += new Vector2(normal.x, normal.y - 1f) * offset;
                x = result.x;
            }

            float influence = rollers.Length > 0 ? 0f : getTopInfluence(getTopPercent(x, end, end, shift));//not moved by the suspension if there are rollers
            float percent = Mathf.Clamp01((x + end) / (end * 2f));
            boneWeights[endBones[0]] += (1f - influence) * percent;
            boneWeights[endBones[1]] += (1f - influence) * (1f - percent);
            addRoadWeights(x, influence, boneWeights, positions);
            return result;
        }

        private float getNewTopHeight(float x, float end, float shift, float lower)
        {
            if (!hasCustomTop) { return getTopHeight(x, end, shift, lower); }
            int side = x > supports[0].x ? 0 : x < supports[1].x ? 1 : -1;//-1 if between the supports
            if (side >= 0 && isTight[side]) { return getTightHeight(x, side); }

            float height = rollers.Length > 0 ? getRollerHeight(x, end, side) : getSmoothMax(getHangingHeight(x, end, shift, lower), supports[0].y);
            //the belt can not go through the end wheels
            int closest = x > 0f ? 0 : 1;
            float distance = Mathf.Max(0f, end - Mathf.Abs(x));
            float radius = endRadius + endSizes[closest];
            if (!isTight[closest] && distance < radius && (rollers.Length == 0 || supports[closest].y != topEnds[closest].y || rollerSlope != 0f))
            {
                float top = getCurve(topProfile, 1f) + endHeights[closest] + endSizes[closest];
                height = Mathf.Max(height, top - radius + Mathf.Sqrt(radius * radius - distance * distance));
            }
            return height;
        }

        /// <summary>
        /// Returns the height of the belt if it is only supported by the end wheels
        /// </summary>
        private float getHangingHeight(float x, float end, float shift, float lower)
        {
            float slope = (topLine[0].y - topLine[1].y) / (topLine[0].x - topLine[1].x);
            return topLine[1].y + (x - topLine[1].x) * slope + getTopHeight(x, end, shift, lower) - getCurve(topProfile, 1f);
        }

        /// <summary>
        /// Returns the height of the belt if it is supported by return rollers
        /// </summary>
        /// <param name="side">0 or 1 if between an end wheel and the closest roller, otherwise -1</param>
        private float getRollerHeight(float x, float end, int side)
        {
            float previous = -end;
            float next = end;
            foreach (float roller in rollers)
            {
                if (roller <= x) { previous = roller; }
                else { next = roller; break; }
            }
            //straight between the rollers, with a small amount of sag
            float gap = Mathf.Max(0.0001f, next - previous);
            float percent = Mathf.Clamp01((x - previous) / gap);
            float sag = 4f * percent * (1f - percent) * gap * ROLLER_SAG;
            if (side < 0) { return supports[0].y + (x - supports[0].x) * rollerSlope - sag; }
            //curve from the first or last roller to the end wheel, continues the slope of the rollers
            float amount = side == 0 ? percent : 1f - percent;
            float slope = (side == 0 ? rollerSlope : -rollerSlope) * gap;
            return supports[side].y - sag + (topEnds[side].y - supports[side].y) * amount * amount * (3f - 2f * amount) + slope * amount * (1f - amount) * (1f - amount);
        }

        private static float getSmoothMax(float a, float b)
        {
            const float range = 0.02f;
            float x = Mathf.Max(0f, range - Mathf.Abs(a - b)) / range;
            return Mathf.Max(a, b) + x * x * range * 0.25f;
        }

        /// <summary>
        /// Returns the height of the belt between an end wheel and the closest support, while it is pulled up by the support
        /// </summary>
        private float getTightHeight(float x, int side)
        {
            float direction = side == 0 ? 1f : -1f;
            float distance = (x - supports[side].x) * direction;
            if (distance < Mathf.Sin(topAngles[side]) * supportRadius)//around the support
            {
                return supports[side].y - supportRadius + Mathf.Sqrt(Mathf.Max(0f, supportRadius * supportRadius - distance * distance));
            }
            return topEnds[side].y + (x - topEnds[side].x) * direction * Mathf.Tan(topAngles[side]);
        }

        /// <summary>
        /// Measures the upper part of the belt, so that its links can be spaced evenly.  Returns its length.
        /// </summary>
        private float createTopPath(float end, float shift, float lower)
        {
            const int count = 400;
            topPath = new float[count + 1];
            float start = topEnds[1].x;
            float step = (topEnds[0].x - start) / count;
            float previous = getNewTopHeight(start, end, shift, lower);
            for (int i = 1; i <= count; i++)
            {
                float height = getNewTopHeight(start + step * i, end, shift, lower);
                topPath[i] = topPath[i - 1] + Mathf.Sqrt(step * step + (height - previous) * (height - previous));
                previous = height;
            }
            return topPath[count];
        }

        /// <summary>
        /// Converts an evenly spaced position between the end wheels to one with the same portion of the belt on both sides
        /// </summary>
        private float getTopPathPosition(float x, float end)
        {
            int count = topPath.Length - 1;
            float distance = Mathf.Clamp01((x + end) / (end * 2f)) * topPath[count];
            int first = 0, last = count;
            while (last - first > 1)
            {
                int middle = (first + last) / 2;
                if (topPath[middle] <= distance) { first = middle; }
                else { last = middle; }
            }
            float percent = (distance - topPath[first]) / Mathf.Max(0.000001f, topPath[last] - topPath[first]);
            return topEnds[1].x + (first + percent) * (topEnds[0].x - topEnds[1].x) / count;
        }

        private float getTopHeight(float x, float end, float shift, float lower)
        {
            float percent = getTopPercent(x, end, end, shift);
            return getCurve(topProfile, percent) - lower * getTopInfluence(percent);
        }

        private void addLowerWeights(LowerPath.Section section, float percent, float x, float[] boneWeights, Vector2[] positions)
        {
            int side = section.side > 0f ? 0 : 1;
            int road = roadBones[side == 0 ? 0 : roadBones.Count - 1];
            switch (section.type)
            {
                case LowerPath.SectionType.END_WHEEL:
                    boneWeights[endBones[side]] = 1f;
                    break;
                case LowerPath.SectionType.RAMP:
                    float roadWeight = side == 0 ? percent : 1f - percent;//the path starts at the positive end
                    boneWeights[road] = roadWeight;
                    boneWeights[endBones[side]] = 1f - roadWeight;
                    break;
                case LowerPath.SectionType.ROAD_WHEEL:
                    boneWeights[road] = 1f;
                    break;
                default:
                    addRoadWeights(x, 1f, boneWeights, positions);
                    break;
            }
        }

        /// <summary>
        /// Divides the input weight between the closest two road wheels
        /// </summary>
        private void addRoadWeights(float x, float weight, float[] boneWeights, Vector2[] positions)
        {
            int index = 0;
            while (index < roadBones.Count - 2 && x < positions[roadBones[index + 1]].x) { index++; }
            float first = positions[roadBones[index]].x;
            float second = positions[roadBones[index + 1]].x;
            float percent = first == second ? 0f : Mathf.Clamp01((first - x) / (first - second));
            percent = percent * percent * (3f - 2f * percent);//keeps the belt level close to each of the wheels while the suspension moves
            boneWeights[roadBones[index]] += weight * (1f - percent);
            boneWeights[roadBones[index + 1]] += weight * percent;
        }

        /// <summary>
        /// There will be at most four bones with a weight.  Unity expects them in order of their weight.
        /// </summary>
        private static BoneWeight getBoneWeight(float[] boneWeights)
        {
            int[] indices = new int[4];
            float[] values = new float[4];
            for (int i = 0; i < boneWeights.Length; i++)
            {
                float value = boneWeights[i];
                int index = i;
                if (value <= 0f) { continue; }
                for (int k = 0; k < 4; k++)
                {
                    if (value <= values[k]) { continue; }
                    float v = values[k]; values[k] = value; value = v;
                    int n = indices[k]; indices[k] = index; index = n;
                }
            }
            BoneWeight result = new BoneWeight();
            result.boneIndex0 = indices[0];
            result.boneIndex1 = indices[1];
            result.boneIndex2 = indices[2];
            result.boneIndex3 = indices[3];
            result.weight0 = values[0];
            result.weight1 = values[1];
            result.weight2 = values[2];
            result.weight3 = values[3];
            return result;
        }

        /// <summary>
        /// Rotates a direction in mesh space, in the plane of the length and vertical axes
        /// </summary>
        private Vector3 rotate(Vector3 direction, float sin, float cos)
        {
            Vector3 world = toWorld.MultiplyVector(direction);
            float x = Vector3.Dot(world, axis);
            float y = Vector3.Dot(world, up);
            world += axis * (x * cos - y * sin - x) + up * (x * sin + y * cos - y);
            return toMesh.MultiplyVector(world).normalized;
        }

    }
}
