using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace KSPWheel
{
    /// <summary>
    /// Keeps KSP's vessel anchor off KSPWheel craft until they have remained
    /// stationary for at least half a second, with or without brakes.
    /// A tank turn is not stationary even when linear vessel speed is zero.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public class KSPWheelAnchorGuard : VesselModule
    {
        private const float RequiredStopSeconds = 0.5f;
        private const float StoppedSpeedSquared = 0.0001f; // (0.01 m/s)^2
        private const float MovingSpeedSquared = 0.0025f; // (0.05 m/s)^2
        private const float StoppedAngularSpeedSquared = 0.000076154f; // (0.5 degrees/s)^2
        private const float MovingAngularSpeedSquared = 0.00761544f; // (5 degrees/s)^2
        private const float DriveInputThreshold = 0.01f;
        private const float SearchInterval = 3f; // seconds

        private float stoppedSeconds;
        private bool hasKSPWheel;
        private bool hasDrivenMotor;
        private bool hasTankSteeringMotor;
        private bool anchorPermitted;

        // Searching all modules of a vessel is slow, so the result is kept until the vessel changes.
        private readonly List<KSPWheelMotor> motors = new List<KSPWheelMotor>();
        private bool searchRequired = true;
        private int searchedPartCount;
        private float nextSearchTime;

        protected override void OnStart()
        {
            base.OnStart();
            GameEvents.onVesselWasModified.Add(OnVesselModified);
            StartCoroutine(RemovePrematureAnchors());
        }

        public void OnDestroy()
        {
            GameEvents.onVesselWasModified.Remove(OnVesselModified);
        }

        private void OnVesselModified(Vessel modified)
        {
            if (modified == vessel) { searchRequired = true; }
        }

        public void FixedUpdate()
        {
            RefreshWheelState();
            if (!hasKSPWheel || vessel == null || !vessel.loaded || vessel.packed || HasDriveInput())
            {
                ResetGate();
            }
            else if (anchorPermitted)
            {
                // Once qualified, leave an existing anchor alone. Only clear
                // permission after KSP has released it and the craft moves away.
                if (!vessel.IsAnchored && (vessel.rb_velocity.sqrMagnitude > MovingSpeedSquared
                    || vessel.angularVelocity.sqrMagnitude > MovingAngularSpeedSquared))
                {
                    ResetGate();
                }
            }
            else if (IsStopped())
            {
                stoppedSeconds = Mathf.Min(RequiredStopSeconds, stoppedSeconds + Time.fixedDeltaTime);
                if (stoppedSeconds >= RequiredStopSeconds) { anchorPermitted = true; }
            }
            else
            {
                stoppedSeconds = 0f;
            }

            // Covers anchors left from loading or a frame without rendering.
            RemovePrematureAnchor();
        }

        public void LateUpdate()
        {
            // Run after Vessel.LateUpdate so Unity destroys an early joint before
            // the next physics step. End-of-frame removal remains a fallback.
            RemovePrematureAnchor();
        }

        private IEnumerator RemovePrematureAnchors()
        {
            WaitForEndOfFrame endOfFrame = new WaitForEndOfFrame();
            while (true)
            {
                yield return endOfFrame;
                // Vessel.LateUpdate creates stock anchors; this runs afterward,
                // before the next physics step.
                RemovePrematureAnchor();
            }
        }

        private void RemovePrematureAnchor()
        {
            if (!hasKSPWheel || vessel == null || !vessel.loaded || vessel.packed) { return; }
            // Steering can begin after the last physics tick. Release the joint
            // before it can hold a zero-radius turn at the next physics step.
            if (HasDriveInput() || vessel.angularVelocity.sqrMagnitude > MovingAngularSpeedSquared)
            {
                ResetGate();
            }
            if (vessel.IsAnchored && !anchorPermitted)
            {
                vessel.ResetRBAnchor();
            }
        }

        private bool IsStopped()
        {
            return vessel.rb_velocity.sqrMagnitude <= StoppedSpeedSquared
                && vessel.angularVelocity.sqrMagnitude <= StoppedAngularSpeedSquared
                && !HasDriveInput();
        }

        private bool HasDriveInput()
        {
            if (vessel == null || vessel.ctrlState == null) { return false; }
            FlightCtrlState controls = vessel.ctrlState;
            return (hasDrivenMotor && Mathf.Abs(controls.wheelThrottle + controls.wheelThrottleTrim) > DriveInputThreshold)
                || (hasTankSteeringMotor && Mathf.Abs(controls.wheelSteer + controls.wheelSteerTrim) > DriveInputThreshold);
        }

        private void ResetGate()
        {
            stoppedSeconds = 0f;
            anchorPermitted = false;
        }

        private void RefreshWheelState()
        {
            int partCount = vessel == null || vessel.Parts == null ? 0 : vessel.Parts.Count;
            // The timer is only for changes made by other mods that are not reported to the game.
            if (searchRequired || partCount != searchedPartCount || Time.fixedTime >= nextSearchTime || !UpdateMotorState())
            {
                FindWheels(partCount);
                UpdateMotorState();
            }
        }

        private void FindWheels(int partCount)
        {
            searchRequired = false;
            searchedPartCount = partCount;
            nextSearchTime = Time.fixedTime + SearchInterval;
            hasKSPWheel = false;
            motors.Clear();
            for (int i = 0; i < partCount; i++)
            {
                Part part = vessel.Parts[i];
                if (part == null) { continue; }
                foreach (PartModule module in part.Modules)
                {
                    if (module is KSPWheelBase) { hasKSPWheel = true; }
                    KSPWheelMotor motor = module as KSPWheelMotor;
                    if (motor != null) { motors.Add(motor); }
                }
            }
        }

        /// <summary>
        /// Motors can be locked or limited at any time, so this is checked every tick.
        /// Returns false if any of the motors are no longer part of this vessel.
        /// </summary>
        private bool UpdateMotorState()
        {
            hasDrivenMotor = false;
            hasTankSteeringMotor = false;
            bool valid = true;
            for (int i = 0; i < motors.Count; i++)
            {
                KSPWheelMotor motor = motors[i];
                if (motor == null)
                {
                    valid = false;
                    continue;
                }
                if (motor.vessel != vessel) { valid = false; }
                if (motor.motorLocked || motor.motorOutput <= 0f) { continue; }
                hasDrivenMotor = true;
                if (motor.tankSteering && !motor.steeringLocked) { hasTankSteeringMotor = true; }
            }
            return valid;
        }
    }
}
