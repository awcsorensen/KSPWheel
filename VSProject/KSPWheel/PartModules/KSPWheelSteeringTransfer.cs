using System.Collections.Generic;

namespace KSPWheel
{
    /// <summary>
    /// Passes the power absorbed by the steering brakes on the inside tracks of a turn to the outside tracks, similar to a regenerative steering gearbox.<para/>
    /// Tracks update one at a time, so the power collected during one physics tick is handed out during the next.
    /// </summary>
    public static class KSPWheelSteeringTransfer
    {
        private class VesselTransfer
        {
            public float time = -1f;
            //power (kW) collected from braking tracks, during this tick and the previous tick
            public float power;
            public float prevPower;
            //combined weight of the tracks asking for power, during this tick and the previous tick
            public float weight;
            public float prevWeight;
        }

        private static Dictionary<Vessel, VesselTransfer> vessels = new Dictionary<Vessel, VesselTransfer>();

        /// <summary>
        /// Clear all tracked vessels.  Should be called on scene change.
        /// </summary>
        public static void reset()
        {
            vessels.Clear();
        }

        /// <summary>
        /// Add power (kW) from a braking track
        /// </summary>
        public static void addPower(Vessel vessel, float power, float time, float deltaTime)
        {
            getData(vessel, time, deltaTime).power += power;
        }

        /// <summary>
        /// Returns the power (kW) available to an outside track.  Power is split between tracks by the input weight.
        /// </summary>
        public static float takePower(Vessel vessel, float weight, float time, float deltaTime)
        {
            VesselTransfer data = getData(vessel, time, deltaTime);
            data.weight += weight;
            return data.prevWeight <= 0 ? 0f : data.prevPower * weight / data.prevWeight;
        }

        private static VesselTransfer getData(Vessel vessel, float time, float deltaTime)
        {
            VesselTransfer data;
            if (!vessels.TryGetValue(vessel, out data))
            {
                data = new VesselTransfer();
                vessels.Add(vessel, data);
            }
            if (data.time != time)//first track to update during this tick
            {
                bool stale = time - data.time > deltaTime * 1.5f;//tracks were not steering, old values are no longer valid
                data.prevPower = stale ? 0f : data.power;
                data.prevWeight = stale ? 0f : data.weight;
                data.power = 0f;
                data.weight = 0f;
                data.time = time;
            }
            return data;
        }
    }
}
