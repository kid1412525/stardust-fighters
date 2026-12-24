// Compile-check stubs ONLY (never part of the Unity project — this folder is outside Assets).
// Minimal shapes of the package APIs the game uses, so Tools/check/check.sh can run without Unity.
// If you need another member of these packages, add its signature here.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine.InputSystem
{
    namespace Controls
    {
        public class ButtonControl { public bool isPressed => false; public bool wasPressedThisFrame => false; public bool wasReleasedThisFrame => false; public float ReadValue() => 0f; }
        public class KeyControl : ButtonControl { }
        public class Vector2Control { public Vector2 ReadValue() => default; }
        public class StickControl : Vector2Control { public ButtonControl up, down, left, right; }
        public class DpadControl : Vector2Control { public ButtonControl up, down, left, right; }
        public class AxisControl { public float ReadValue() => 0f; }
    }
    public enum Key { None, Space, Enter, Escape, LeftShift, RightShift, Tab, A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z, Digit1, Digit2, Digit3, Digit4, UpArrow, DownArrow, LeftArrow, RightArrow, F1, F2, F3, F4, F5 }
    public class Keyboard
    {
        public static Keyboard current => null;
        public Controls.KeyControl this[Key k] => null;
        public Controls.KeyControl wKey, aKey, sKey, dKey, qKey, eKey, rKey, fKey, spaceKey, leftShiftKey, rightShiftKey, escapeKey, enterKey, tabKey, upArrowKey, downArrowKey, leftArrowKey, rightArrowKey, pKey;
        public Controls.ButtonControl anyKey;
    }
    public class Mouse
    {
        public static Mouse current => null;
        public Controls.Vector2Control position, delta, scroll;
        public Controls.ButtonControl leftButton, rightButton, middleButton;
    }
    public class Gamepad
    {
        public static Gamepad current => null;
        public Controls.StickControl leftStick, rightStick;
        public Controls.DpadControl dpad;
        public Controls.ButtonControl buttonSouth, buttonEast, buttonWest, buttonNorth, leftShoulder, rightShoulder, leftTrigger, rightTrigger, startButton, selectButton, leftStickButton, rightStickButton;
    }
}

namespace UnityEngine.Rendering
{
    public class VolumeParameter<T> { public T value; public bool overrideState; public void Override(T v) { value = v; overrideState = true; } }
    public class FloatParameter : VolumeParameter<float> { }
    public class MinFloatParameter : FloatParameter { }
    public class ClampedFloatParameter : FloatParameter { }
    public class ColorParameter : VolumeParameter<Color> { }
    public class BoolParameter : VolumeParameter<bool> { }
    public class Vector2Parameter : VolumeParameter<Vector2> { }
    public class Vector4Parameter : VolumeParameter<Vector4> { }
    public class IntParameter : VolumeParameter<int> { }
    public class ClampedIntParameter : IntParameter { }
    public class VolumeComponent : ScriptableObject { public bool active; }
    public class VolumeProfile : ScriptableObject
    {
        public T Add<T>(bool overrides = false) where T : VolumeComponent => null;
        public bool TryGet<T>(out T c) where T : VolumeComponent { c = null; return false; }
    }
    public class Volume : MonoBehaviour { public bool isGlobal; public float priority, weight; public VolumeProfile profile; public VolumeProfile sharedProfile; }
}

namespace UnityEngine.Rendering.Universal
{
    using UnityEngine.Rendering;
    public enum TonemappingMode { None, Neutral, ACES }
    public enum DepthOfFieldMode { Off, Gaussian, Bokeh }
    public enum FilmGrainLookup { Thin1, Thin2, Medium1, Medium2, Medium3, Medium4, Medium5, Medium6, Large01, Large02, Custom }
    public enum AntialiasingMode { None, FastApproximateAntialiasing, SubpixelMorphologicalAntiAliasing, TemporalAntiAliasing }
    public enum AntialiasingQuality { Low, Medium, High }
    public class TonemappingModeParameter : VolumeParameter<TonemappingMode> { }
    public class DepthOfFieldModeParameter : VolumeParameter<DepthOfFieldMode> { }
    public class FilmGrainLookupParameter : VolumeParameter<FilmGrainLookup> { }
    public class Bloom : VolumeComponent { public MinFloatParameter threshold, intensity; public ClampedFloatParameter scatter; public ColorParameter tint; public BoolParameter highQualityFiltering; }
    public class Tonemapping : VolumeComponent { public TonemappingModeParameter mode; }
    public class Vignette : VolumeComponent { public ColorParameter color; public Vector2Parameter center; public ClampedFloatParameter intensity, smoothness; public BoolParameter rounded; }
    public class ColorAdjustments : VolumeComponent { public FloatParameter postExposure; public ClampedFloatParameter contrast, saturation, hueShift; public ColorParameter colorFilter; }
    public class ChromaticAberration : VolumeComponent { public ClampedFloatParameter intensity; }
    public enum MotionBlurQuality { Low, Medium, High }
    public class MotionBlurQualityParameter : VolumeParameter<MotionBlurQuality> { }
    public class MotionBlur : VolumeComponent { public MotionBlurQualityParameter quality; public ClampedFloatParameter intensity, clamp; }
    public class LensDistortion : VolumeComponent { public ClampedFloatParameter intensity, xMultiplier, yMultiplier, scale; }
    public class FilmGrain : VolumeComponent { public FilmGrainLookupParameter type; public ClampedFloatParameter intensity, response; }
    public class DepthOfField : VolumeComponent
    {
        public DepthOfFieldModeParameter mode;
        public MinFloatParameter gaussianStart, gaussianEnd; public ClampedFloatParameter gaussianMaxRadius; public BoolParameter highQualitySampling;
        public MinFloatParameter focusDistance; public ClampedFloatParameter aperture, focalLength; public ClampedIntParameter bladeCount;
    }
    public class WhiteBalance : VolumeComponent { public ClampedFloatParameter temperature, tint; }
    public class LiftGammaGain : VolumeComponent { public Vector4Parameter lift, gamma, gain; }
    public class SplitToning : VolumeComponent { public ColorParameter shadows, highlights; public ClampedFloatParameter balance; }
    public class ShadowsMidtonesHighlights : VolumeComponent { public Vector4Parameter shadows, midtones, highlights; }
    public enum CameraRenderType { Base, Overlay }
    public class UniversalAdditionalCameraData : MonoBehaviour
    {
        public CameraRenderType renderType { get; set; } public List<Camera> cameraStack => null; public bool requiresColorTexture, requiresDepthTexture;
        public bool renderPostProcessing, renderShadows, stopNaN, dithering;
        public AntialiasingMode antialiasing; public AntialiasingQuality antialiasingQuality;
        public LayerMask volumeLayerMask;
    }
    public class UniversalAdditionalLightData : MonoBehaviour { public bool usePipelineSettings; }
    public class UniversalRenderPipelineAsset : ScriptableObject
    {
        public float renderScale { get; set; } public int msaaSampleCount { get; set; } public float shadowDistance { get; set; }
        public bool supportsHDR { get; set; } public int shadowCascadeCount { get; set; }
    }
    public static class UniversalRenderPipeline { public static UniversalRenderPipelineAsset asset => null; }
    public static class CameraExtensions { public static UniversalAdditionalCameraData GetUniversalAdditionalCameraData(this Camera c) => null; }
}

#if NO_HANDS
namespace Star
{
    public static class Hands { public static bool On => false; public static System.Func<string, float, UnityEngine.Vector3> Where; public static void Init(int part) { } public static void Tick(float udt) { } }
}
#endif
