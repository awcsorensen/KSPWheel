using System;
using System.Collections.Generic;
using UnityEngine;

namespace KSPWheel
{
    /// <summary>
    /// Replacement for stock wheel motor module.<para/>
    /// Manages wheel motor input and resource use.
    /// TODO:
    /// Traction control / anti-slip.
    /// Torque curve vs rpm.
    /// </summary>
    public class KSPWheelBrakes : KSPWheelSubmodule
    {

        [KSPField]
        public float maxBrakeTorque = 0f;

        [KSPField]
        public float brakeResponse = 0f;
        
        [KSPField]
        public bool brakesLocked = false;

        [KSPField(guiName = "Brakes Limit", guiActive = true, guiActiveEditor = true, isPersistant = true),
         UI_FloatRange(minValue = 0f, maxValue = 100f, stepIncrement = 0.5f, suppressEditorShipModified = true)]
        public float brakeLimit = 100f;

        [KSPField(guiName = "ABS", guiActive = false, guiActiveEditor = false, isPersistant = true),
         UI_Toggle(affectSymCounterparts = UI_Scene.Editor, disabledText = "Off", enabledText = "On", scene = UI_Scene.All)]
        public bool antiLockBrakes = true;

        [KSPField(guiName = "ABS Brake Softening", guiActive = false, guiActiveEditor = false, isPersistant = true,
            guiFormat = "F0", guiUnits = "%"),
         UI_FloatRange(minValue = 0f, maxValue = 100f, stepIncrement = 1f, affectSymCounterparts = UI_Scene.Editor, suppressEditorShipModified = true)]
        public float antiLockAggressiveness = 0f;

        [KSPField]
        public bool showGUIBrakeLimit = true;

        public float torqueOutput;

        private float brakeInput;
        private bool supportsAntiLockBrakes;
        private ModuleStatusLight statusLightModule;
        private KSPWheelTracks[] tracks;

        private void brakeLimitUpdated(BaseField field, System.Object obj)
        {
            this.wheelGroupUpdate(int.Parse(controller.wheelGroup), m =>
            {
                m.brakeLimit = brakeLimit;
            });
        }

        private void antiLockBrakesUpdated(BaseField field, object obj)
        {
            Action<KSPWheelBrakes> updateBrakes = m =>
            {
                if (m.supportsAntiLockBrakes && !m.brakesLocked)
                {
                    m.antiLockBrakes = antiLockBrakes;
                    m.onUIControlsUpdated(m.controller.showControls);
                }
            };
            this.wheelGroupUpdate(int.Parse(controller.wheelGroup), updateBrakes);
            if (HighLogic.LoadedSceneIsEditor)
            {
                this.symmetryUpdate(updateBrakes);
            }
        }

        private void antiLockAggressivenessUpdated(BaseField field, object obj)
        {
            this.wheelGroupUpdate(int.Parse(controller.wheelGroup), m =>
            {
                if (m.supportsAntiLockBrakes && !m.brakesLocked)
                {
                    m.antiLockAggressiveness = antiLockAggressiveness;
                }
            });
        }

        [KSPAction(actionGroup = KSPActionGroup.Brakes, guiName = "Brakes")]
        public void brakesAction(KSPActionParam p)
        {
            //NOOP - blank method stub to get an AG action to show up in the AG list...
            //what a stupid system....
        }

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            Fields[nameof(brakeLimit)].uiControlEditor.onFieldChanged = Fields[nameof(brakeLimit)].uiControlFlight.onFieldChanged = brakeLimitUpdated;
            Fields[nameof(antiLockBrakes)].uiControlEditor.onFieldChanged = Fields[nameof(antiLockBrakes)].uiControlFlight.onFieldChanged = antiLockBrakesUpdated;
            Fields[nameof(antiLockAggressiveness)].uiControlEditor.onFieldChanged =
                Fields[nameof(antiLockAggressiveness)].uiControlFlight.onFieldChanged = antiLockAggressivenessUpdated;
        }

        internal override void postControllerSetup()
        {
            base.postControllerSetup();
            supportsAntiLockBrakes = Array.Exists(part.GetComponents<KSPWheelAdjustableGear>(),
                gear => gear.baseModuleIndex == baseModuleIndex);
        }

        public void Start()
        {
            statusLightModule = part.GetComponent<ModuleStatusLight>();
            tracks = this.getControllerSubmodules<KSPWheelTracks>();
        }

        internal override string getModuleInfo()
        {
            return "Brake Torque: " + maxBrakeTorque;
        }

        internal override void onUIControlsUpdated(bool show)
        {
            base.onUIControlsUpdated(show);
            bool showBrakes = show && !brakesLocked && showGUIBrakeLimit;
            Fields[nameof(brakeLimit)].guiActive = Fields[nameof(brakeLimit)].guiActiveEditor = showBrakes;
            bool showAntiLockBrakes = showBrakes && supportsAntiLockBrakes;
            Fields[nameof(antiLockBrakes)].guiActive = Fields[nameof(antiLockBrakes)].guiActiveEditor = showAntiLockBrakes;
            BaseField softening = Fields[nameof(antiLockAggressiveness)];
            bool showSoftening = showAntiLockBrakes && antiLockBrakes;
            if (softening.guiActive != showSoftening || softening.guiActiveEditor != showSoftening)
            {
                softening.guiActive = softening.guiActiveEditor = showSoftening;
                MonoUtilities.RefreshPartContextWindow(part);
            }
        }

        internal override void preWheelPhysicsUpdate()
        {
            base.preWheelPhysicsUpdate();
            float bI = brakesLocked ? 1 : part.vessel.ActionGroups[Actions[nameof(brakesAction)].actionGroup] ? 1 : 0;
            if (!brakesLocked && brakeResponse > 0 && bI > 0)
            {
                bI = Mathf.Lerp(brakeInput, bI, brakeResponse * Time.deltaTime);
            }

            brakeInput = bI;
            wheel.antiLockBrakes = supportsAntiLockBrakes && !brakesLocked && antiLockBrakes;
            wheel.antiLockAggressiveness = Mathf.Clamp01(antiLockAggressiveness / 100f);
            float release = 0f;
            if (!brakesLocked && tracks != null && tracks.Length > 0) { release = tracks[0].brakeRelease; }//allow tracks to rotate the vessel while braked
            torqueOutput = wheel.brakeTorque = controller.GetScaledMotorTorque(maxBrakeTorque) * brakeInput * (brakeLimit * 0.01f) * (1f - release);
        }

        internal override void preWheelFrameUpdate()
        {
            base.preWheelFrameUpdate();
            if (statusLightModule != null)
            {
                statusLightModule.SetStatus(brakeInput != 0);
            }
        }

    }
}
