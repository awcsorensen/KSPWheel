using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace KSPWheel
{
    /// <summary>
    /// The part of the track module that lets the user change the size and shape of the track in the editor: length, road wheels, sprockets, return rollers, and frame.
    /// </summary>
    public partial class KSPWheelTracks
    {
        /// <summary>
        /// Shows the controls for the size and shape of the track, which are separate from the other wheel controls.
        /// The order of the fields below is also their order in the right-click menu.
        /// </summary>
        [KSPField(guiName = "Show Track Customization", guiActive = false, guiActiveEditor = true, isPersistant = true),
         UI_Toggle(scene = UI_Scene.Editor, enabledText = "Shown", disabledText = "Hidden", suppressEditorShipModified = true, affectSymCounterparts = UI_Scene.None)]
        public bool showTrackCustomization = false;

        /// <summary>
        /// If true, the limits of the track customization sliders are moved by one order of magnitude: lower limits are divided by 10 (or multiplied if negative), and upper limits are multiplied by 10.
        /// Enabling the limits again does not change the track; the range of each slider then includes its current value.<para/>
        /// Does not change those that are given by the shape of the track, e.g. the wheels always stay between the sprockets.
        /// </summary>
        [KSPField(guiName = "Disable Customization Limits", guiActive = false, guiActiveEditor = false, isPersistant = true),
         UI_Toggle(scene = UI_Scene.Editor, enabledText = "Yes", disabledText = "No", suppressEditorShipModified = true, affectSymCounterparts = UI_Scene.None)]
        public bool disableCustomizationLimits = false;

        /// <summary>
        /// True if the limits were disabled at some point, and the current position of the road wheels is only possible without them.  This keeps everything in place if the limits are enabled again.
        /// </summary>
        [KSPField(isPersistant = true)]
        public bool keepWithoutLimits = false;

        //number and spacing of the road wheels and the spacing of the rollers when the limits were last updated; always within the range of their sliders
        private float previousWheelCount = 0f;
        private float previousWheelSpacing = 0f;
        private float previousRollerSpacing = 0f;

        private bool hasWideLimits { get { return disableCustomizationLimits || keepWithoutLimits; } }

        private const float MAX_ANGLE = 80f;//of the return rollers, a vertical row cannot support the belt

        /// <summary>
        /// Used in place of the scale control of the controller, so that it is next to the other track controls.  The value is stored in the controller.
        /// </summary>
        [KSPField(guiName = "Scale", guiActive = false, guiActiveEditor = false, isPersistant = false, guiUnits = "x"),
         UI_FloatEdit(suppressEditorShipModified = true, minValue = 0.1f, maxValue = 10f, incrementLarge = 1f, incrementSmall = 0.25f, incrementSlide = 0.01f, sigFigs = 2)]
        public float trackScale = 1f;

        [KSPField(guiName = "Width", guiActive = false, guiActiveEditor = false, isPersistant = false, guiUnits = "x"),
         UI_FloatEdit(suppressEditorShipModified = true, minValue = 0.1f, maxValue = 10f, incrementLarge = 1f, incrementSmall = 0.25f, incrementSlide = 0.01f, sigFigs = 2)]
        public float trackWidth = 1f;

        /// <summary>
        /// If true, the length slider is available in the editor.  Config only.  Disabled by default, as it depends on how the model is set up.
        /// </summary>
        [KSPField]
        public bool allowLengthScaling = false;

        [KSPField]
        public float minLength = 0.9f;

        [KSPField]
        public float maxLength = 1.5f;

        /// <summary>
        /// Length of the track compared to its default.  Changes the spacing of the wheels, but not their size.
        /// If the road wheels have their own spacing, this only changes the end wheels (sprockets) and the frame.
        /// </summary>
        [KSPField(guiName = "Length", guiActive = false, guiActiveEditor = false, isPersistant = true, guiUnits = "x"),
         UI_FloatEdit(suppressEditorShipModified = true, minValue = 0.9f, maxValue = 1.5f, incrementLarge = 0.25f, incrementSmall = 0.05f, incrementSlide = 0.01f, sigFigs = 2)]
        public float lengthScale = 1f;

        /// <summary>
        /// Name of the mesh of the frame that the wheels are attached to; or multiple names, separated by commas.  If specified, the frame can be hidden in the editor.
        /// </summary>
        [KSPField]
        public string frameMesh = string.Empty;

        /// <summary>
        /// If false, the frame is not visible.  Its colliders are not changed, as they are needed to select and attach the part.
        /// </summary>
        [KSPField(guiName = "Frame", guiActive = false, guiActiveEditor = false, isPersistant = true),
         UI_Toggle(enabledText = "Shown", disabledText = "Hidden", suppressEditorShipModified = true)]
        public bool showFrame = true;

        /// <summary>
        /// If true, the road wheel slider is available in the editor.  Config only.  Disabled by default, as it depends on how the model is set up.
        /// </summary>
        [KSPField]
        public bool allowWheelCount = false;

        [KSPField]
        public float minWheelCount = 3f;

        /// <summary>
        /// Upper limit for the number of road wheels.  May be further limited by the length of the track.
        /// </summary>
        [KSPField]
        public float maxWheelCount = 16f;

        /// <summary>
        /// Number of road wheels that can be added beyond those that fit the current length of the track.  The wheels will overlap.
        /// </summary>
        [KSPField]
        public float extraWheelCount = 1f;

        /// <summary>
        /// Number of road wheels.  Zero uses the default number for the model.
        /// </summary>
        [KSPField(guiName = "Road Wheels", guiActive = false, guiActiveEditor = false, isPersistant = true),
         UI_FloatRange(minValue = 3f, maxValue = 16f, stepIncrement = 1f, suppressEditorShipModified = true)]
        public float roadWheelCount = 0f;

        /// <summary>
        /// If true, and allowWheelCount is also true, the road wheels have their own spacing slider.  If false, they are moved along with the length of the track.
        /// </summary>
        [KSPField]
        public bool allowWheelSpacing = true;

        /// <summary>
        /// Lower limit for the spacing of the road wheels.  The links of the track start to fold into each other below roughly 0.6.
        /// </summary>
        [KSPField]
        public float minWheelSpacing = 0.65f;

        /// <summary>
        /// Upper limit for the spacing of the road wheels.  Also limited by the length of the track, so that they do not touch the end wheels.
        /// </summary>
        [KSPField]
        public float maxWheelSpacing = 3f;

        /// <summary>
        /// Distance between the first and last road wheels, compared to the default.  Zero uses the length of the track, for vessels from before this setting existed.
        /// </summary>
        [KSPField(guiName = "Road Wheel Spacing", guiActive = false, guiActiveEditor = false, isPersistant = true, guiUnits = "x", guiFormat = "F2"),
         UI_FloatRange(minValue = 0.65f, maxValue = 3f, stepIncrement = 0.01f, suppressEditorShipModified = true)]
        public float roadWheelSpacing = 0f;

        /// <summary>
        /// How far the road wheels can move into the end wheels (sprockets), compared to the distance at which they touch.  Zero stops them as soon as they touch.
        /// </summary>
        [KSPField]
        public float sprocketOverlap = 0.1f;

        /// <summary>
        /// If true, and allowWheelCount is also true, the height of the road wheels can be adjusted.
        /// </summary>
        [KSPField]
        public bool allowWheelDrop = true;

        [KSPField]
        public float minWheelDrop = 0.5f;

        /// <summary>
        /// Upper limit for the drop of the road wheels.  There may be a gap between the suspension and the frame if this is too high.
        /// </summary>
        [KSPField]
        public float maxWheelDrop = 1.75f;

        /// <summary>
        /// Height of the end wheels (sprockets) above the road wheels, compared to the default.
        /// </summary>
        [KSPField(guiName = "Road Wheel Drop", guiActive = false, guiActiveEditor = false, isPersistant = true, guiUnits = "x", guiFormat = "F2"),
         UI_FloatRange(minValue = 0.5f, maxValue = 1.75f, stepIncrement = 0.01f, suppressEditorShipModified = true)]
        public float roadWheelDrop = 1f;

        /// <summary>
        /// If true, and allowWheelCount is also true, the road wheels can be moved forwards and backwards.
        /// </summary>
        [KSPField]
        public bool allowWheelOffset = true;

        /// <summary>
        /// Moves the road wheels towards the front (positive) or rear (negative) of the vessel, as a percentage of the space between the road wheels and the end wheels.
        /// </summary>
        [KSPField(guiName = "Road Wheel Offset", guiActive = false, guiActiveEditor = false, isPersistant = true, guiUnits = "%", guiFormat = "F0"),
         UI_FloatRange(minValue = -100f, maxValue = 100f, stepIncrement = 1f, suppressEditorShipModified = true)]
        public float roadWheelOffset = 0f;

        /// <summary>
        /// If true, and allowWheelCount is also true, the toggle for the height and size of the end wheels (sprockets) is available in the editor.
        /// </summary>
        [KSPField]
        public bool allowSprocketAdjust = true;

        /// <summary>
        /// If false, both sprockets use their default model, height, and size, and their controls are hidden.  Their values are kept.
        /// </summary>
        [KSPField(guiName = "Adjust Sprockets", guiActive = false, guiActiveEditor = false, isPersistant = true),
         UI_Toggle(enabledText = "On", disabledText = "Off", suppressEditorShipModified = true)]
        public bool adjustSprockets = false;

        /// <summary>
        /// If true, the front sprocket uses the model of a road wheel (the same one as the return rollers), at the size of the sprocket.  Requires returnRollerMesh to be specified.
        /// </summary>
        [KSPField(guiName = "Front Sprocket Model", guiActive = false, guiActiveEditor = false, isPersistant = true),
         UI_Toggle(enabledText = "Road Wheel", disabledText = "Sprocket", suppressEditorShipModified = true)]
        public bool frontSprocketWheel = false;

        [KSPField(guiName = "Rear Sprocket Model", guiActive = false, guiActiveEditor = false, isPersistant = true),
         UI_Toggle(enabledText = "Road Wheel", disabledText = "Sprocket", suppressEditorShipModified = true)]
        public bool rearSprocketWheel = false;

        [KSPField]
        public float minSprocketHeight = -0.3f;

        [KSPField]
        public float maxSprocketHeight = 0.5f;

        /// <summary>
        /// Distance that the front sprocket is raised, in meters at the default scale of the part
        /// </summary>
        [KSPField(guiName = "Front Sprocket Height", guiActive = false, guiActiveEditor = false, isPersistant = true, guiUnits = "m", guiFormat = "F2"),
         UI_FloatRange(minValue = -0.3f, maxValue = 0.5f, stepIncrement = 0.01f, suppressEditorShipModified = true)]
        public float frontSprocketHeight = 0f;

        [KSPField(guiName = "Rear Sprocket Height", guiActive = false, guiActiveEditor = false, isPersistant = true, guiUnits = "m", guiFormat = "F2"),
         UI_FloatRange(minValue = -0.3f, maxValue = 0.5f, stepIncrement = 0.01f, suppressEditorShipModified = true)]
        public float rearSprocketHeight = 0f;

        [KSPField]
        public float minSprocketSize = 0.5f;

        [KSPField]
        public float maxSprocketSize = 2.5f;

        /// <summary>
        /// Diameter of the front sprocket compared to its default.  Its width does not change.
        /// </summary>
        [KSPField(guiName = "Front Sprocket Size", guiActive = false, guiActiveEditor = false, isPersistant = true, guiUnits = "x", guiFormat = "F2"),
         UI_FloatRange(minValue = 0.5f, maxValue = 2.5f, stepIncrement = 0.01f, suppressEditorShipModified = true)]
        public float frontSprocketSize = 1f;

        [KSPField(guiName = "Rear Sprocket Size", guiActive = false, guiActiveEditor = false, isPersistant = true, guiUnits = "x", guiFormat = "F2"),
         UI_FloatRange(minValue = 0.5f, maxValue = 2.5f, stepIncrement = 0.01f, suppressEditorShipModified = true)]
        public float rearSprocketSize = 1f;

        private bool hasSprocketSize = false;
        private bool hasSprocketModel = false;

        private bool hasSprockets { get { return allowSprocketAdjust && roadWheelHandler != null && trackLengthHandler != null && trackLengthHandler.hasEndWheels; } }

        /// <summary>
        /// If true, the track has return rollers that support the upper part of the belt.  Config only.  Also requires allowWheelCount.
        /// </summary>
        [KSPField]
        public bool allowReturnRollers = false;

        /// <summary>
        /// If false, the rollers are removed and the upper part of the belt uses its default shape.  The other roller settings are kept.
        /// </summary>
        [KSPField(guiName = "Use Return Rollers", guiActive = false, guiActiveEditor = false, isPersistant = true),
         UI_Toggle(enabledText = "On", disabledText = "Off", suppressEditorShipModified = true)]
        public bool returnRollersEnabled = true;

        /// <summary>
        /// Name of the mesh of the road wheel that the return rollers are copied from
        /// </summary>
        [KSPField]
        public string returnRollerMesh = string.Empty;

        [KSPField]
        public float minRollerCount = 1f;

        /// <summary>
        /// Upper limit for the number of return rollers.  They will overlap if there is not enough space.
        /// </summary>
        [KSPField]
        public float maxRollerCount = 16f;

        [KSPField(guiName = "Return Rollers", guiActive = false, guiActiveEditor = false, isPersistant = true),
         UI_FloatRange(minValue = 1f, maxValue = 16f, stepIncrement = 1f, suppressEditorShipModified = true)]
        public float returnRollerCount = 4f;

        [KSPField]
        public float minRollerSize = 0.1f;

        [KSPField]
        public float maxRollerSize = 1.5f;

        /// <summary>
        /// Diameter of the return rollers compared to the road wheels.  Their width does not change.
        /// </summary>
        [KSPField(guiName = "Return Roller Size", guiActive = false, guiActiveEditor = false, isPersistant = true, guiUnits = "x", guiFormat = "F2"),
         UI_FloatRange(minValue = 0.1f, maxValue = 1.5f, stepIncrement = 0.01f, suppressEditorShipModified = true)]
        public float returnRollerSize = 0.4f;

        [KSPField]
        public float minRollerSpacing = 0.1f;

        /// <summary>
        /// Upper limit for the spacing of the return rollers.  Also limited so that they stay between the end wheels.
        /// </summary>
        [KSPField]
        public float maxRollerSpacing = 5f;

        /// <summary>
        /// Distance between the return rollers, compared to being evenly spaced between the end wheels
        /// </summary>
        [KSPField(guiName = "Return Roller Spacing", guiActive = false, guiActiveEditor = false, isPersistant = true, guiUnits = "x", guiFormat = "F2"),
         UI_FloatRange(minValue = 0.1f, maxValue = 5f, stepIncrement = 0.01f, suppressEditorShipModified = true)]
        public float returnRollerSpacing = 1f;

        /// <summary>
        /// Moves the return rollers towards the front (positive) or rear (negative) of the vessel, as a percentage of the space between the rollers and the end wheels.
        /// </summary>
        [KSPField(guiName = "Return Roller Offset", guiActive = false, guiActiveEditor = false, isPersistant = true, guiUnits = "%", guiFormat = "F0"),
         UI_FloatRange(minValue = -100f, maxValue = 100f, stepIncrement = 1f, suppressEditorShipModified = true)]
        public float returnRollerOffset = 0f;

        /// <summary>
        /// Negative values raise the rollers above the end wheels
        /// </summary>
        [KSPField]
        public float minRollerDrop = -0.25f;

        [KSPField]
        public float maxRollerDrop = 0.5f;

        /// <summary>
        /// Distance that the return rollers and the upper part of the belt are lowered, in meters at the default scale of the part
        /// </summary>
        [KSPField(guiName = "Return Roller Drop", guiActive = false, guiActiveEditor = false, isPersistant = true, guiUnits = "m", guiFormat = "F2"),
         UI_FloatRange(minValue = -0.25f, maxValue = 0.5f, stepIncrement = 0.01f, suppressEditorShipModified = true)]
        public float returnRollerDrop = 0f;

        [KSPField]
        public float minRollerAngle = -15f;

        [KSPField]
        public float maxRollerAngle = 15f;

        /// <summary>
        /// Angle of the row of return rollers.  Positive raises the rollers at the front of the vessel, and lowers the ones at the rear.
        /// </summary>
        [KSPField(guiName = "Return Roller Angle", guiActive = false, guiActiveEditor = false, isPersistant = true, guiUnits = " deg", guiFormat = "F1"),
         UI_FloatRange(minValue = -15f, maxValue = 15f, stepIncrement = 0.5f, suppressEditorShipModified = true)]
        public float returnRollerAngle = 0f;

        /// <summary>
        /// If true, a thinner copy of the roller is added to each of the return rollers, to attach it to the frame.  Only visual.
        /// </summary>
        [KSPField(guiName = "Return Roller Axles", guiActive = false, guiActiveEditor = false, isPersistant = true),
         UI_Toggle(enabledText = "On", disabledText = "Off", suppressEditorShipModified = true)]
        public bool rollerAxles = true;

        [KSPField]
        public float minAxleSize = 0.05f;

        [KSPField]
        public float maxAxleSize = 1.5f;

        /// <summary>
        /// Diameter of the axles compared to the return rollers.  Their width is the same as that of the rollers.
        /// </summary>
        [KSPField(guiName = "Axle Size", guiActive = false, guiActiveEditor = false, isPersistant = true, guiUnits = "x", guiFormat = "F2"),
         UI_FloatRange(minValue = 0.05f, maxValue = 1.5f, stepIncrement = 0.01f, suppressEditorShipModified = true)]
        public float axleSize = 0.3f;

        [KSPField]
        public float minAxleOffset = -0.5f;

        [KSPField]
        public float maxAxleOffset = 0.5f;

        /// <summary>
        /// Distance that the axles stick out of the rollers, in meters at the default scale of the part.  Positive is towards the frame, negative is towards the outside.
        /// </summary>
        [KSPField(guiName = "Axle Offset", guiActive = false, guiActiveEditor = false, isPersistant = true, guiUnits = "m", guiFormat = "F2"),
         UI_FloatRange(minValue = -0.5f, maxValue = 0.5f, stepIncrement = 0.01f, suppressEditorShipModified = true)]
        public float axleOffset = 0.1f;

        private bool hasRollers = false;
        private bool shapeSetupFailed = false;

        /// <summary>
        /// 1 if the length axis of the track points towards the front of the vessel, -1 if it points towards the rear.  Zero if not known yet.
        /// </summary>
        [KSPField(isPersistant = true)]
        public float offsetDirection = 0f;

        /// <summary>
        /// Direction of the length axis compared to the root part, from when offsetDirection was last updated
        /// </summary>
        [KSPField(isPersistant = true)]
        public Vector3 offsetReference = Vector3.zero;

        private bool hasWheelSpacing { get { return allowWheelSpacing && roadWheelHandler != null; } }

        private bool hasWheelDrop { get { return allowWheelDrop && roadWheelHandler != null && trackLengthHandler != null && trackLengthHandler.hasEndWheels; } }

        private bool hasWheelOffset { get { return allowWheelOffset && roadWheelHandler != null && trackLengthHandler != null && trackLengthHandler.hasEndWheels; } }

        private KSPWheelTrackLength trackLengthHandler;
        private KSPWheelRoadWheels roadWheelHandler;

        private float beltFactor { get { return trackLengthHandler == null ? 1f : trackLengthHandler.beltFactor; } }

        //order of the controls in the right-click menu; any fields that are not listed are between these two groups, in the order that they are declared in
        private static readonly string[] firstControls = new string[]
        {
            nameof(motorOutput), nameof(gearRatio), nameof(motorLocked), nameof(invertMotor),
            nameof(invertSteering), nameof(steeringLocked), nameof(halfTrackSteering),
            nameof(steerBrake), nameof(steerBrakeFadeSpeed), nameof(steerBrakeRelease),
            nameof(trackLength)
        };
        private static readonly string[] lastControls = new string[]
        {
            nameof(invertTrackTexture), nameof(editorRotation),
            nameof(maxDrivenSpeed), nameof(motorCurRPM), nameof(torqueOut), nameof(powerOutKW), nameof(powerInKW), nameof(powerEff), nameof(guiResourceUse)
        };

        /// <summary>
        /// Settings that change the shape of the track, see onTrackAdjusted()
        /// </summary>
        private static readonly string[] shapeSettings = new string[]
        {
            nameof(lengthScale), nameof(roadWheelCount), nameof(roadWheelSpacing), nameof(roadWheelOffset), nameof(roadWheelDrop), nameof(adjustSprockets),
            nameof(frontSprocketWheel), nameof(rearSprocketWheel), nameof(frontSprocketHeight), nameof(rearSprocketHeight), nameof(frontSprocketSize),
            nameof(rearSprocketSize), nameof(returnRollersEnabled), nameof(returnRollerCount), nameof(returnRollerSize), nameof(returnRollerSpacing),
            nameof(returnRollerOffset), nameof(returnRollerDrop), nameof(returnRollerAngle), nameof(rollerAxles), nameof(axleSize), nameof(axleOffset)
        };

        public override void OnAwake()
        {
            base.OnAwake();
            //needs to be done here, before anything else uses the fields.  KSP copies the values of fields by their index when duplicating a part,
            //so the order always has to be the same for every copy of this module, including the prefab
            sortControls();
        }

        private void setupCustomization()
        {
            updateScaleControls();
            Fields[nameof(showTrackCustomization)].uiControlEditor.onFieldChanged = onCustomizationToggled;
            Fields[nameof(trackScale)].uiControlEditor.onFieldChanged = onTrackScaleAdjusted;
            Fields[nameof(trackWidth)].uiControlEditor.onFieldChanged = onTrackScaleAdjusted;
            Fields[nameof(disableCustomizationLimits)].uiControlEditor.onFieldChanged = onLimitsToggled;
            Fields[nameof(showFrame)].uiControlEditor.onFieldChanged = onFrameToggled;
            foreach (string name in shapeSettings) { Fields[name].uiControlEditor.onFieldChanged = onTrackAdjusted; }
            updateLimits();
        }

        /// <summary>
        /// Controls are listed in the order of the fields, which would otherwise always have those of KSPWheelMotor last
        /// </summary>
        private void sortControls()
        {
            List<BaseField> fields = new List<BaseField>();
            for (int i = 0; i < Fields.Count; i++) { fields.Add(Fields[i]); }
            fields = fields.OrderBy(m => getControlOrder(m.name)).ToList();//does not change the order of equal values
            for (int i = 0; i < fields.Count; i++) { Fields[i] = fields[i]; }
        }

        private static int getControlOrder(string name)
        {
            int index = Array.IndexOf(firstControls, name);
            if (index >= 0) { return index - firstControls.Length; }
            return Array.IndexOf(lastControls, name) + 1;//zero if not in either list
        }

        private void onCustomizationToggled(BaseField field, System.Object obj)
        {
            this.symmetryUpdate(m =>
            {
                m.showTrackCustomization = showTrackCustomization;
                m.onUIControlsUpdated(m.controller.showControls);
            });
        }

        /// <summary>
        /// Returns a value that is one order of magnitude lower than the lower limit of a slider.  Values below the normal limit are always allowed, as the limits may have been disabled when they were set.
        /// </summary>
        private static float low(float limit)
        {
            return limit < 0f ? limit * 10f : limit * 0.1f;
        }

        /// <summary>
        /// Returns a value that is one order of magnitude higher than the upper limit of a slider
        /// </summary>
        private static float high(float limit)
        {
            return limit < 0f ? limit * 0.1f : limit * 10f;
        }

        /// <summary>
        /// Updates the range of all sliders.  If the limits are enabled, the range is extended to the current value if needed, as the slider would change the value otherwise.
        /// Those that also depend on the shape of the track are updated by setLength().
        /// </summary>
        private void updateLimits()
        {
            setRange(nameof(trackScale), controller.minScale, controller.maxScale);
            setRange(nameof(trackWidth), controller.minScale, controller.maxScale);
            setRange(nameof(lengthScale), minLength, maxLength);
            setRange(nameof(roadWheelDrop), minWheelDrop, maxWheelDrop);
            setRange(nameof(frontSprocketHeight), minSprocketHeight, maxSprocketHeight);
            setRange(nameof(rearSprocketHeight), minSprocketHeight, maxSprocketHeight);
            setRange(nameof(frontSprocketSize), minSprocketSize, maxSprocketSize);
            setRange(nameof(rearSprocketSize), minSprocketSize, maxSprocketSize);
            setRange(nameof(returnRollerCount), minRollerCount, maxRollerCount, 1f);
            setRange(nameof(returnRollerSize), minRollerSize, maxRollerSize);
            setRange(nameof(returnRollerDrop), minRollerDrop, maxRollerDrop);
            setRange(nameof(returnRollerAngle), minRollerAngle, maxRollerAngle, -MAX_ANGLE, MAX_ANGLE);
            setRange(nameof(axleSize), minAxleSize, maxAxleSize);
            setRange(nameof(axleOffset), minAxleOffset, maxAxleOffset);
            previousWheelCount = roadWheelCount;
            previousWheelSpacing = roadWheelSpacing;
            previousRollerSpacing = returnRollerSpacing;
            if (trackLengthHandler != null) { trackLengthHandler.setOverlap(hasWideLimits ? high(sprocketOverlap) : sprocketOverlap); }
        }

        /// <param name="lowest">lowest value that can be used even if the limits are disabled</param>
        /// <param name="highest">highest value that can be used even if the limits are disabled</param>
        private void setRange(string name, float min, float max, float lowest = float.MinValue, float highest = float.MaxValue)
        {
            float value = (float)Fields[name].GetValue(this);
            min = Mathf.Max(lowest, disableCustomizationLimits ? low(min) : Mathf.Min(min, value));
            max = Mathf.Min(highest, disableCustomizationLimits ? high(max) : Mathf.Max(max, value));
            UI_Control control = Fields[name].uiControlEditor;
            UI_FloatEdit edit = control as UI_FloatEdit;
            if (edit != null)
            {
                edit.minValue = min;
                edit.maxValue = max;
                return;
            }
            UI_FloatRange range = (UI_FloatRange)control;
            range.minValue = min;
            range.maxValue = max;
        }

        /// <summary>
        /// Returns true if the current position of the road wheels is not possible with the normal limits
        /// </summary>
        private bool requiresWideLimits()
        {
            if (trackLengthHandler == null || roadWheelHandler == null) { return false; }
            if (hasWheelOffset && roadWheelOffset != 0f) { return true; }//depends on the space to the sprockets
            float spacing = hasWheelSpacing ? roadWheelSpacing : lengthScale;
            if (roadWheelCount > roadWheelHandler.getMaxCount(spacing, extraWheelCount, maxWheelCount)) { return true; }
            if (!hasWheelSpacing) { return false; }
            trackLengthHandler.setOverlap(sprocketOverlap);
            return roadWheelSpacing > Mathf.Min(maxWheelSpacing, trackLengthHandler.getMaxSpacing(lengthScale, hasWheelDrop ? roadWheelDrop : 1f)) + 0.001f;
        }

        private void onLimitsToggled(BaseField field, System.Object obj)
        {
            keepWithoutLimits = !disableCustomizationLimits && requiresWideLimits();
            this.symmetryUpdate(m =>
            {
                m.disableCustomizationLimits = disableCustomizationLimits;
                m.keepWithoutLimits = keepWithoutLimits;
                m.updateLimits();
                m.setLength(m.lengthScale);//updates the range of the remaining sliders
                //these controls do not update by themselves
                m.updateUIFloatEditControl(nameof(m.trackScale), m.trackScale);
                m.updateUIFloatEditControl(nameof(m.trackWidth), m.trackWidth);
                m.updateUIFloatEditControl(nameof(m.lengthScale), m.lengthScale);
            });
        }

        private void onTrackScaleAdjusted(BaseField field, System.Object obj)
        {
            bool scaleChanged = controller.scale != trackScale;
            controller.scale = trackScale;
            controller.width = trackWidth;
            //these also update the symmetry counterparts
            if (scaleChanged) { controller.onScaleAdjusted(field, obj); }
            else { controller.onWidthAdjusted(field, obj); }
        }

        /// <summary>
        /// Shows the current scale of the part in the controls of this module
        /// </summary>
        private void updateScaleControls()
        {
            trackScale = controller.scale;
            trackWidth = controller.width;
        }

        internal override void onScaleUpdated()
        {
            base.onScaleUpdated();
            updateScaleControls();
        }

        private void onFrameToggled(BaseField field, System.Object obj)
        {
            this.symmetryUpdate(m =>
            {
                m.showFrame = showFrame;
                m.updateFrame();
            });
        }

        private void updateFrame()
        {
            if (string.IsNullOrEmpty(frameMesh)) { return; }
            Transform model = part.transform.FindRecursive("model");//do not include any attached parts
            foreach (string name in frameMesh.Split(','))
            {
                bool found = false;
                foreach (Transform transform in model.FindChildren(name.Trim()))
                {
                    Renderer renderer = transform.GetComponent<Renderer>();//not from its children, as those may be the wheels
                    if (renderer == null) { continue; }
                    renderer.enabled = showFrame;
                    found = true;
                }
                if (!found) { MonoBehaviour.print("KSPWheel: Could not find frame mesh " + name.Trim() + " of part " + part.name); }
            }
        }

        public void Start()
        {
            updateFrame();
            //done here rather than in OnStart, so that all of the other modules have found their transforms
            if (!allowLengthScaling && roadWheelHandler == null) { return; }
            try
            {
                if (!allowLengthScaling) { lengthScale = 1f; }
                trackLengthHandler = new KSPWheelTrackLength(part, controller, smrIndex, allowWheelSpacing || allowWheelDrop || allowWheelOffset || allowSprocketAdjust ? roadWheelHandler : null, sprocketOverlap);
                trackLengthHandler.setOverlap(hasWideLimits ? high(sprocketOverlap) : sprocketOverlap);
                setupRollers();
                if (hasSprockets) { setupSprockets(); }
                if (HighLogic.LoadedSceneIsEditor) { updateOffsetDirection(); }
                setLength(lengthScale);
            }
            catch (Exception e)
            {
                MonoBehaviour.print("KSPWheel: Could not set up length scaling for part " + part.name + ": " + e);
                trackLengthHandler = null;
                roadWheelHandler = null;
                hasRollers = hasSprocketSize = hasSprocketModel = false;
                shapeSetupFailed = true;
            }
            showCustomizationControls();//some of them may not be supported by this track
        }

        private void setupRollers()
        {
            if (!allowReturnRollers) { return; }
            try
            {
                hasRollers = roadWheelHandler != null && trackLengthHandler.setupRollers(returnRollerMesh);
            }
            catch (Exception e)
            {
                MonoBehaviour.print("KSPWheel: Could not add return rollers to part " + part.name + ": " + e);
            }
        }

        private void showSprocketControls(bool show)
        {
            Fields[nameof(adjustSprockets)].guiActiveEditor = show;
            Fields[nameof(frontSprocketWheel)].guiActiveEditor = Fields[nameof(rearSprocketWheel)].guiActiveEditor = show && adjustSprockets && hasSprocketModel;
            Fields[nameof(frontSprocketHeight)].guiActiveEditor = Fields[nameof(rearSprocketHeight)].guiActiveEditor = show && adjustSprockets;
            Fields[nameof(frontSprocketSize)].guiActiveEditor = Fields[nameof(rearSprocketSize)].guiActiveEditor = show && adjustSprockets && hasSprocketSize;
        }

        private void setupSprockets()
        {
            try
            {
                hasSprocketSize = trackLengthHandler.setupSprockets();
            }
            catch (Exception e)
            {
                MonoBehaviour.print("KSPWheel: Could not set up the size of the sprockets for part " + part.name + ": " + e);
            }
            try
            {
                hasSprocketModel = hasSprocketSize && trackLengthHandler.setupEndRoadWheels(returnRollerMesh);
            }
            catch (Exception e)
            {
                MonoBehaviour.print("KSPWheel: Could not set up the road wheel model of the sprockets for part " + part.name + ": " + e);
            }
        }

        private void updateSprockets()
        {
            if (!hasSprockets) { return; }
            frontSprocketHeight = Mathf.Clamp(frontSprocketHeight, low(minSprocketHeight), high(maxSprocketHeight));
            rearSprocketHeight = Mathf.Clamp(rearSprocketHeight, low(minSprocketHeight), high(maxSprocketHeight));
            frontSprocketSize = Mathf.Clamp(frontSprocketSize, low(minSprocketSize), high(maxSprocketSize));
            rearSprocketSize = Mathf.Clamp(rearSprocketSize, low(minSprocketSize), high(maxSprocketSize));
            showSprocketControls(showTrackCustomization);
            float[] heights = new float[] { 0f, 0f };
            float[] sizes = new float[] { 1f, 1f };
            int front = offsetDirection < 0 ? 1 : 0;
            bool[] models = new bool[2];
            if (adjustSprockets)
            {
                models[front] = frontSprocketWheel;
                models[1 - front] = rearSprocketWheel;
                heights[front] = frontSprocketHeight;
                heights[1 - front] = rearSprocketHeight;
                sizes[front] = frontSprocketSize;
                sizes[1 - front] = rearSprocketSize;
            }
            trackLengthHandler.setEndWheels(heights, sizes, models);
        }

        private void showRollerControls(bool show)
        {
            Fields[nameof(returnRollersEnabled)].guiActiveEditor = show;
            show = show && returnRollersEnabled;
            Fields[nameof(returnRollerCount)].guiActiveEditor = Fields[nameof(returnRollerSize)].guiActiveEditor = show;
            Fields[nameof(returnRollerSpacing)].guiActiveEditor = Fields[nameof(returnRollerOffset)].guiActiveEditor = Fields[nameof(returnRollerDrop)].guiActiveEditor = Fields[nameof(returnRollerAngle)].guiActiveEditor = show;
            Fields[nameof(rollerAxles)].guiActiveEditor = show;
            Fields[nameof(axleSize)].guiActiveEditor = Fields[nameof(axleOffset)].guiActiveEditor = show && rollerAxles;
        }

        private void updateRollers()
        {
            if (!hasRollers) { return; }
            returnRollerSize = Mathf.Clamp(returnRollerSize, low(minRollerSize), high(maxRollerSize));
            returnRollerCount = Mathf.Max(1f, Mathf.Clamp(Mathf.Round(returnRollerCount), low(minRollerCount), high(maxRollerCount)));
            returnRollerDrop = Mathf.Clamp(returnRollerDrop, low(minRollerDrop), high(maxRollerDrop));
            returnRollerOffset = Mathf.Clamp(returnRollerOffset, -100f, 100f);
            returnRollerAngle = Mathf.Clamp(returnRollerAngle, Mathf.Max(-MAX_ANGLE, low(minRollerAngle)), Mathf.Min(MAX_ANGLE, high(maxRollerAngle)));
            axleSize = Mathf.Clamp(axleSize, low(minAxleSize), high(maxAxleSize));
            axleOffset = Mathf.Clamp(axleOffset, low(minAxleOffset), high(maxAxleOffset));
            trackLengthHandler.setAxles(rollerAxles, axleSize, axleOffset);
            float max = Mathf.Min(disableCustomizationLimits ? high(maxRollerSpacing) : Mathf.Max(maxRollerSpacing, returnRollerSpacing, previousRollerSpacing), trackLengthHandler.getMaxRollerSpacing(lengthScale, (int)returnRollerCount));
            max = Mathf.Max(low(minRollerSpacing), Mathf.Floor(max * 100f + 0.01f) * 0.01f);
            returnRollerSpacing = Mathf.Clamp(returnRollerSpacing, low(minRollerSpacing), max);
            if (HighLogic.LoadedSceneIsEditor) { this.updateUIFloatRangeControl(nameof(returnRollerSpacing), returnRollerSpacing, disableCustomizationLimits ? low(minRollerSpacing) : Mathf.Min(minRollerSpacing, returnRollerSpacing), max, 0.01f); }
            showRollerControls(showTrackCustomization);
            if (!returnRollersEnabled)
            {
                trackLengthHandler.setRollers(0, returnRollerSize);
                return;
            }
            float direction = offsetDirection < 0 ? -1f : 1f;
            trackLengthHandler.setRollers((int)returnRollerCount, returnRollerSize, returnRollerSpacing, returnRollerOffset * 0.01f * direction, returnRollerDrop, returnRollerAngle * direction);
        }

        public void LateUpdate()
        {
            if ((hasRollers || hasSprocketSize) && trackLengthHandler != null) { trackLengthHandler.update(); }
            if (roadWheelHandler != null && trackLengthHandler != null) { roadWheelHandler.update(); }
        }

        /// <summary>
        /// Called by the controller while it is creating its wheels.
        /// </summary>
        internal void setupRoadWheels(KSPWheelBase controller, List<KSPWheelBase.KSPWheelData> wheelData)
        {
            if (!allowWheelCount) { return; }
            try
            {
                roadWheelHandler = new KSPWheelRoadWheels(part, controller, wheelData);
                if (roadWheelCount <= 0) { roadWheelCount = roadWheelHandler.defaultCount; }
                float length = allowLengthScaling ? Mathf.Clamp(lengthScale, low(minLength), high(maxLength)) : 1f;
                if (roadWheelSpacing <= 0) { roadWheelSpacing = length; }
                limitWheelCount(allowWheelSpacing ? roadWheelSpacing : length);
                if (HighLogic.LoadedSceneIsFlight) { roadWheelHandler.setupWheels(wheelData, (int)roadWheelCount); }
            }
            catch (Exception e)
            {
                MonoBehaviour.print("KSPWheel: Could not set up the road wheels for part " + part.name + ": " + e);
                roadWheelHandler = null;
                allowWheelCount = false;
            }
        }

        private void limitWheelSpacing(float drop)
        {
            float max = Mathf.Min(disableCustomizationLimits ? high(maxWheelSpacing) : Mathf.Max(maxWheelSpacing, keepWithoutLimits ? Mathf.Max(roadWheelSpacing, previousWheelSpacing) : 0f), trackLengthHandler.getMaxSpacing(lengthScale, drop));
            max = Mathf.Max(low(minWheelSpacing), Mathf.Floor(max * 100f + 0.01f) * 0.01f);
            roadWheelSpacing = Mathf.Clamp(roadWheelSpacing, low(minWheelSpacing), max);
            if (HighLogic.LoadedSceneIsEditor) { this.updateUIFloatRangeControl(nameof(roadWheelSpacing), roadWheelSpacing, disableCustomizationLimits ? low(minWheelSpacing) : Mathf.Min(minWheelSpacing, roadWheelSpacing), max, 0.01f); }
        }

        private void limitWheelCount(float spacing)
        {
            int min = roadWheelHandler.getMinCount(low(minWheelCount));
            int max = Mathf.Max(min, roadWheelHandler.getMaxCount(spacing, hasWideLimits ? high(extraWheelCount) : extraWheelCount, hasWideLimits ? high(maxWheelCount) : maxWheelCount));
            roadWheelCount = Mathf.Clamp(Mathf.Round(roadWheelCount), min, max);
            if (!HighLogic.LoadedSceneIsEditor) { return; }
            if (!disableCustomizationLimits)
            {
                min = Mathf.Min(roadWheelHandler.getMinCount(minWheelCount), (int)roadWheelCount);
                max = Mathf.Max(roadWheelHandler.getMaxCount(spacing, extraWheelCount, maxWheelCount), (int)roadWheelCount, Mathf.Min(max, (int)previousWheelCount));
            }
            this.updateUIFloatRangeControl(nameof(roadWheelCount), roadWheelCount, min, max, 1f);
        }

        private void onTrackAdjusted(BaseField field, System.Object obj)
        {
            this.symmetryUpdate(m =>//starts with this track, which also applies the limits to the settings
            {
                if (m != this)
                {
                    foreach (string name in shapeSettings) { m.Fields[name].SetValue(Fields[name].GetValue(this), m); }
                }
                m.setLength(m.lengthScale);
            });
        }

        /// <summary>
        /// Editor only.  Finds out which end of this track is towards the front of the vessel, as tracks on opposite sides of a vessel may face in opposite directions.
        /// Only done when the part was rotated compared to the rest of the vessel, so that nothing changes if the entire vessel is rotated.
        /// </summary>
        private void updateOffsetDirection()
        {
            if ((!hasWheelOffset && !hasRollers && !hasSprockets) || EditorLogic.RootPart == null) { return; }
            Vector3 direction = trackLengthHandler.getDirection();
            Vector3 reference = EditorLogic.RootPart.transform.InverseTransformDirection(direction);
            if (offsetDirection != 0 && Vector3.Dot(reference, offsetReference) > 0.999f) { return; }
            offsetReference = reference;
            float previous = offsetDirection;
            offsetDirection = getForwardSign(direction, EditorDriver.editorFacility == EditorFacility.VAB);
            if (offsetDirection != previous && (roadWheelOffset != 0 || returnRollerOffset != 0 || returnRollerAngle != 0 || adjustSprockets)) { setLength(lengthScale); }
        }

        /// <summary>
        /// Returns 1 if the input direction is towards the front of a vessel in the editor, or -1 if it is towards the rear
        /// </summary>
        internal static float getForwardSign(Vector3 direction, bool vab)
        {
            float forward = vab ? direction.y : direction.z;
            if (Mathf.Abs(forward) < 0.3f) { forward = vab ? direction.z : direction.y; }
            if (Mathf.Abs(forward) < 0.3f) { forward = direction.x; }
            return forward < 0 ? -1f : 1f;
        }

        public override void OnDestroy()
        {
            base.OnDestroy();
            if (trackLengthHandler != null) { trackLengthHandler.destroy(); }
        }

        private void setLength(float newLength)
        {
            lengthScale = allowLengthScaling ? Mathf.Clamp(newLength, low(minLength), high(maxLength)) : 1f;
            if (trackLengthHandler == null) { return; }
            float drop = 1f, shift = 0f, spacing = lengthScale;
            updateSprockets();//first, as it changes the limits of the others
            if (hasWheelDrop) { drop = roadWheelDrop = Mathf.Clamp(roadWheelDrop, low(minWheelDrop), high(maxWheelDrop)); }
            if (hasWheelSpacing)
            {
                limitWheelSpacing(drop);
                spacing = roadWheelSpacing;
            }
            if (hasWheelOffset)
            {
                roadWheelOffset = Mathf.Clamp(roadWheelOffset, -100f, 100f);
                shift = roadWheelOffset * 0.01f * (offsetDirection < 0 ? -1f : 1f);
            }
            updateRollers();
            trackLengthHandler.apply(lengthScale, spacing, drop, shift);
            if (hasSprocketSize && HighLogic.LoadedSceneIsFlight) { updateScaleValues(); }//the size of the wheels may have changed
            if (roadWheelHandler != null)
            {
                if (HighLogic.LoadedSceneIsEditor)//cannot be changed in flight
                {
                    limitWheelCount(spacing);
                    roadWheelHandler.setCount((int)roadWheelCount);
                }
                roadWheelHandler.apply(trackLengthHandler, spacing);
            }
            part.SendMessage("GeometryPartModuleRebuildMeshData", SendMessageOptions.DontRequireReceiver);//update FAR voxelization
        }

        private void showCustomizationControls()
        {
            bool customize = showTrackCustomization;//size and shape of the track have their own toggle
            bool shape = customize && !shapeSetupFailed;
            bool wheels = shape && allowWheelCount;
            bool initialized = trackLengthHandler != null;
            Fields[nameof(disableCustomizationLimits)].guiActiveEditor = customize;
            Fields[nameof(trackScale)].guiActiveEditor = customize && controller.allowScaling && controller.showGUIScale;
            Fields[nameof(trackWidth)].guiActiveEditor = customize && controller.allowWidthScaling && controller.showGUIScale;
            Fields[nameof(showFrame)].guiActiveEditor = customize && !string.IsNullOrEmpty(frameMesh);
            Fields[nameof(lengthScale)].guiActiveEditor = shape && allowLengthScaling;
            Fields[nameof(roadWheelCount)].guiActiveEditor = wheels;
            Fields[nameof(roadWheelSpacing)].guiActiveEditor = wheels && allowWheelSpacing;
            Fields[nameof(roadWheelDrop)].guiActiveEditor = wheels && allowWheelDrop && (!initialized || hasWheelDrop);
            Fields[nameof(roadWheelOffset)].guiActiveEditor = wheels && allowWheelOffset && (!initialized || hasWheelOffset);
            showSprocketControls(wheels && allowSprocketAdjust && (!initialized || hasSprockets));
            showRollerControls(wheels && allowReturnRollers && (!initialized || hasRollers));
        }

    }
}
