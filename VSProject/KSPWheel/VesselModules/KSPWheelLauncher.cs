using UnityEngine;
using KSP.UI.Screens;

namespace KSPWheel
{
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class KSPWheelLauncher : MonoBehaviour
    {
        private ApplicationLauncherButton debugAppButton;
        private ApplicationLauncherButton controlsAppButton;

        private bool debugGuiOpen = false;
        private bool controlGuiOpen = false;

        public static KSPWheelLauncher instance;

        private ApplicationLauncher buttonOwner;
        private bool leavingFlight;

        public void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(this);
                return;
            }

            instance = this;
            DontDestroyOnLoad(this);
            GameEvents.onGUIApplicationLauncherReady.Add(RegisterButton);
            GameEvents.onGameSceneLoadRequested.Add(OnSceneLoadRequested);
            GameEvents.onLevelWasLoadedGUIReady.Add(OnSceneReady);
            RegisterButton();
        }

        private void OnSceneReady(GameScenes scene)
        {
            leavingFlight = false;
            KSPWheelSteeringTransfer.reset();
            RegisterButton();
        }

        private void Update()
        {
            if (!leavingFlight && HighLogic.LoadedSceneIsFlight && debugAppButton == null)
                RegisterButton();
        }

        private void RegisterButton()
        {
            if (leavingFlight || debugAppButton != null || !HighLogic.LoadedSceneIsFlight ||
                ApplicationLauncher.Instance == null || HighLogic.CurrentGame == null ||
                !HighLogic.CurrentGame.Parameters.CustomParams<KSPWheelSettings>().debugMode)
                return;

            buttonOwner = ApplicationLauncher.Instance;
            var icon = GameDatabase.Instance.GetTexture(
                "Squad/PartList/SimpleIcons/RDIcon_fuelSystems-highPerformance", false);
            debugAppButton = buttonOwner.AddModApplication(debugGuiEnable, debugGuiDisable,
                null, null, null, null, ApplicationLauncher.AppScenes.FLIGHT, icon);
        }

        private void OnSceneLoadRequested(GameScenes scene)
        {
            leavingFlight = true;
            RemoveButtons();
            //pick up any changes made to settings.cfg, before the parts of the next scene use them
            KSPWheelSettingsMenu.reload();
        }

        private void RemoveButtons()
        {
            debugGuiOpen = false;
            controlGuiOpen = false;
            if (buttonOwner != null)
            {
                if (debugAppButton != null)
                    buttonOwner.RemoveModApplication(debugAppButton);
                if (controlsAppButton != null)
                    buttonOwner.RemoveModApplication(controlsAppButton);
            }

            debugAppButton = null;
            controlsAppButton = null;
            buttonOwner = null;
        }

        public void OnDestroy()
        {
            if (instance != this)
                return;

            GameEvents.onGUIApplicationLauncherReady.Remove(RegisterButton);
            GameEvents.onGameSceneLoadRequested.Remove(OnSceneLoadRequested);
            GameEvents.onLevelWasLoadedGUIReady.Remove(OnSceneReady);
            RemoveButtons();
            instance = null;
        }

        public void OnGUI()
        {
            if (debugGuiOpen)
            {
                FlightIntegrator fi = FlightIntegrator.ActiveVesselFI;
                if (fi != null && fi.Vessel != null)
                {
                    fi.Vessel.GetComponent<KSPWheelVesselDebug>()?.drawGUI();
                }
            }
            if (controlGuiOpen)
            {
                FlightIntegrator fi = FlightIntegrator.ActiveVesselFI;
                if (fi != null && fi.Vessel != null)
                {
                    fi.Vessel.GetComponent<KSPWheelVesselControl>().drawGUI();
                }
            }
        }

        public void debugGuiEnable()
        {
            debugGuiOpen = true;
        }

        public void debugGuiDisable()
        {
            debugGuiOpen = false;
        }

        public void controlGuiEnable()
        {
            controlGuiOpen = false;
            FlightIntegrator fi = FlightIntegrator.ActiveVesselFI;
            if (fi == null || fi.Vessel == null)
            {
                return;
            }
            controlGuiOpen = true;
        }

        public void controlGuiDisable()
        {
            controlGuiOpen = false;
        }

    }
}
