using EFT;
using EFT.InventoryLogic;
using EFT.Animations;
using EFT.CameraControl;
using EFT.UI;
using EFT.UI.Settings;
using HarmonyLib;
using SPT.Reflection.Patching;
using System;
using System.Collections;
using System.Reflection;
using Comfort.Common;
using UnityEngine;
using UnityEngine.Rendering;
using System.Text;
using System.Collections.Generic;
using static EFT.Player;

namespace NonPipScopes.ExamplePatches {
    public struct PlayerStatus {
        public Option<Player> PlayerOption;
        public bool IsWeaponReady;
        public bool IsInHideout;
    }

    public static class Helpers {
        public static string CompactCollimator = "55818acf4bdc2dde698b456b";
        public static string Collimator = "55818ad54bdc2ddc698b4569";
        public static string AssaultScope = "55818add4bdc2d5b648b456f";
        public static string OpticScope = "55818ae44bdc2dde698b456c";
        public static string IronSight = "55818ac54bdc2d5b648b456e";
        public static string SpecialScope = "55818aeb4bdc2ddc698b456a";
        public static string[] Scopes = new string[] { CompactCollimator, Collimator, AssaultScope, OpticScope, IronSight, SpecialScope };

        public static bool IsScope(Mod mod) {
            foreach (string scopeTypeId in Scopes) {
                if (mod.GetType() == TemplateIdToObjectMappingsClass.TypeTable[scopeTypeId]) {
                    return true;
                }
            }

            return false;
        }

        public static PlayerStatus GetPlayerStatus() {
            var gameWorld = Singleton<GameWorld>.Instance;
            if (!gameWorld) {
                return new PlayerStatus() {
                    PlayerOption = default,
                    IsWeaponReady = false,
                    IsInHideout = false,
                };
            }

            var player = gameWorld.MainPlayer;
            if (!player) {
                return new PlayerStatus() {
                    PlayerOption = default,
                    IsWeaponReady = false,
                    IsInHideout = false,
                };
            }

            return new PlayerStatus() {
                PlayerOption = new Option<Player>(player),
                IsWeaponReady = player.HandsController && player.HandsController.Item != null && player.HandsController.Item is Weapon,
                IsInHideout = player is HideoutPlayer,
            };
        }

        public static string GetGameObjectPath(GameObject obj)
        {
            StringBuilder pathBuilder = new StringBuilder();
            Transform current = obj.transform;

            while (current)
            {
                if (pathBuilder.Length == 0)
                {
                    pathBuilder.Append(current.name);
                }
                else
                {
                    pathBuilder.Append("/");
                    pathBuilder.Append(current.name);
                }

                current = current.parent;
            }

            return pathBuilder.ToString();
        }

        public static List<string> GetAllLayers()
        {
            var result = new List<string>(32);
            for (var i = 0; i < 32; i++)
            {
                result.Add(LayerMask.LayerToName(i));
            }
            return result;
        }

        public static int AddLayer(int layerMask, int layer) {
            return layerMask | 1 << layer;
        }

        public static int RemoveLayer(int layerMask, int layer) {
            return layerMask & ~(1 << layer);
        }

        public static int AddLayerByName(int layerMask, string layerName, List<string> layers) {
            var layer = layers.IndexOf(layerName);
            return AddLayer(layerMask, layer);
        }

        public static int RemoveLayerByName(int layerMask, string layerName, List<string> layers) {
            var layer = layers.IndexOf(layerName);
            return RemoveLayer(layerMask, layer);
        }

        public static bool LayerMaskContains(int layerMask, int layer) {
            return (layerMask & (1 << layer)) != 0;
        }

        public static void PrintLayerMask(int layerMask, List<string> layers) {
            for (var i = 0; i < 32; i++) {
                if (LayerMaskContains(layerMask, i)) {
                    Console.WriteLine(layers[i]);
                }
            }
        }

		public static float CalculateFovZoomed(float fov, float zoom)
		{
            var fovRad = fov * Mathf.Deg2Rad;
            var fovZoomedRad = 2 * Mathf.Atan2(Mathf.Tan(fovRad * 0.5f), zoom);
            var fovZoomed = fovZoomedRad * Mathf.Rad2Deg;
			return fovZoomed;
		}

		public static float CalculateZoomFromFov(float fov, float fovZoomed)
		{
            var fovRad = fov * Mathf.Deg2Rad;
			var fovZoomedRad = fovZoomed * Mathf.Deg2Rad;
			var zoom = Mathf.Tan(fovRad * 0.5f) / Mathf.Tan(fovZoomedRad * 0.5f);
			return zoom;
		}

		// public static float CalculateRibcageScale(float zoom)
		// {

		// }
    }

    // changes "HUD FOV", or how the player model is rendered
    public class Patch_Player_CalculateScaleValueByFov : ModulePatch
    {
        private static TypedFieldInfo<Player, float> _ribcageScaleCompensated;

        protected override MethodBase GetTargetMethod()
        {
            _ribcageScaleCompensated = new TypedFieldInfo<Player, float>("_ribcageScaleCompensated");
            return AccessTools.Method(typeof(Player), nameof(Player.CalculateScaleValueByFov));
        }

        [PatchPrefix]
        public static bool Prefix(Player __instance, ref float fov)
        {
			var pwa = __instance.ProceduralWeaponAnimation;
            var baseFov = pwa.Single_2;
			var scale = 1f;

			if (fov != baseFov)
			{
				// var zoom = Helpers.CalculateZoomFromFov(baseFov, fov);
				// scale = 1f / (zoom * (1.6f / 4f));
				// Logger.LogWarning($"Patch_Player_CalculateScaleValueByFov zoom: {zoom}");
			}

            // var fovManager = Plugin.Instance.FovManager;
            // if (fovManager.FovDataOption.Some(out var fovData) && fovData.Zoom != 1f) {
            //     scale = fovData.Zoom;
            // }

            _ribcageScaleCompensated.Set(__instance, scale);

            return false;
        }
    }

    // reset camera zoom on weapon change and scope switch
    public class Patch_PwaWeaponParamsPatch : ModulePatch
    {
        private static Proxy_ProceduralWeaponAnimation __instance__ = new();
        private static TypedFieldInfo<FirearmController, Player> _playerField = new("_player");

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ProceduralWeaponAnimation), nameof(ProceduralWeaponAnimation.method_23));
        }

        [PatchPostfix]
        private static void PatchPostfix(ref ProceduralWeaponAnimation __instance)
        {
			__instance__.__instance = __instance;

            var firearmController = __instance__._firearmController;
            if (!firearmController) {
                return;
            }

            var player = _playerField.Get(firearmController);
            if (player && player.IsYourPlayer)
            {
                ChangeMainCamFOV(player);
            }

			__instance__.__instance = null;
        }

        public static void ChangeMainCamFOV(Player player)
        {
            var plugin = Plugin.Instance;
            var camera = CameraClass.Instance.Camera;

            var pwa = player.ProceduralWeaponAnimation;
            var firearmController = player.HandsController as FirearmController;

            float baseFov = pwa.Single_2;
            float zoom = 1f;

            if (firearmController
                && pwa.PointOfView == EPointOfView.FirstPerson
                && !pwa.Sprint
                && pwa.IsAiming)
            {
                var sight = pwa.CurrentAimingMod;
                var data = sight.AdjustableOpticData;
                var scopeIndex = sight.SelectedScope;
                var scopeModeIndex = sight.SelectedScopeMode;

                if (data is CollimatorTemplateClass) {
                    Logger.LogWarning($"CollimatorTemplateClass");
                }
                if (data is CompactCollimatorTemplateClass) {
                    Logger.LogWarning($"CompactCollimator");
                }
                if (data is OpticScopeTemplateClass opticScope) {
                    // var zooms = opticScope.Zooms[scopeIndex];
                    // zoom = zooms[scopeModeIndex];
                    Logger.LogWarning($"OpticScope");
                }
                if (data is AssaultScopeTemplateClass assaultScope) {
                    var zooms = assaultScope.Zooms[scopeIndex];
                    zoom = zooms[scopeModeIndex];

                    // var weaponRoot = firearmController.ControllerGameObject;
                    // var handsRoot = player.PlayerBody.BodySkins[EBodyModelPart.Hands];

                    var opticCamera = CameraClass.Instance.OpticCameraManager.Camera;
                    opticCamera.gameObject.SetActive(false);

                    var scope = pwa.CurrentScope.ScopePrefabCache;
                    var opticSight = scope.CurrentModOpticSight;
                    var backLensTransform = opticSight.transform.FindChild("backLens");
                    var backLensMaskTransform = opticSight.transform.FindChild("backLensMask");
                    if (backLensTransform && !backLensMaskTransform) {
                        var backLensMask = new GameObject("backLensMask", typeof(MeshFilter), typeof(MeshRenderer), typeof(BackLensMask));
                        backLensMask.GetComponent<BackLensMask>().Init(backLensTransform);
                        backLensTransform.gameObject.SetActive(false);
                    }

                    Logger.LogWarning($"AssaultScope zoom: {zoom}");
                }
            }

            var resultFov = baseFov;
            if (zoom != 1) {
                var baseFovRad = baseFov * Mathf.Deg2Rad;
                var near = camera.nearClipPlane;
                var height = 2 * near * Mathf.Tan(baseFovRad * 0.5f);
                var resultFovRad = 2 * Mathf.Atan2(height, 2 * zoom * near);
                resultFov = resultFovRad * Mathf.Rad2Deg;
            }

            plugin.FovDataOption = new Option<FovData>(new FovData() {
                BaseFOV = baseFov,
                Zoom = zoom,
                ResultFOV = resultFov,
            });

            // CameraClass.Instance.SetFov(resultFov, 1f);
            // player.CalculateScaleValueByFov(CameraClass.Instance.Fov);
            // player.SetCompensationScale(false);
        }

		public static (float fov, float ribcageScale) CalculateTargetCamera(Player player, bool usesWeapon)
		{
			var pwa = player.ProceduralWeaponAnimation;
            var baseFov = pwa.Single_2;
			if (!usesWeapon)
			{
				return (baseFov, 1f);
			}

            var firearmController = player.HandsController as FirearmController;
			if (!firearmController)
			{
				return (baseFov, 1f);
			}

            var zoom = 1f;
            var sight = pwa.CurrentAimingMod;
            var data = sight.AdjustableOpticData;
            var scopeIndex = sight.SelectedScope;
            var scopeModeIndex = sight.SelectedScopeMode;

            if (data is CollimatorTemplateClass) {
                Logger.LogWarning($"CollimatorTemplateClass");
            }
            if (data is CompactCollimatorTemplateClass) {
                Logger.LogWarning($"CompactCollimator");
            }
            if (data is OpticScopeTemplateClass opticScope) {
                // var zooms = opticScope.Zooms[scopeIndex];
                // zoom = zooms[scopeModeIndex];
                Logger.LogWarning($"OpticScope");
            }
            if (data is AssaultScopeTemplateClass assaultScope) {
                var zooms = assaultScope.Zooms[scopeIndex];
                zoom = zooms[scopeModeIndex];
                Logger.LogWarning($"AssaultScope zoom: {zoom}");
            }

			if (zoom == 1f)
			{
				return (baseFov, 1f);
			}
			else
			{
				var fovZoomed = Helpers.CalculateFovZoomed(baseFov, zoom);
				// 4x -> 1.6
				// 6x -> 2.1
				return (fovZoomed, zoom * 1.6f / 4f);
			}
		}

    }

    public class Patch_OpticSight_LensFade : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(OpticSight), nameof(OpticSight.LensFade));
        }

        [PatchPrefix]
        private static bool PatchPrefix(ref OpticSight __instance, bool isHide = true)
        {
            var lensRenderer = __instance.LensRenderer;
            var opticSightShader = Plugin.Instance.OpticSightShader;
            if (lensRenderer.material.shader.name != opticSightShader.name)
            {
                // I am pretty sure that's the earliest time LensRenderer is used, so we swap its material here

                Logger.LogWarning("Patch_OpticSight_LensFade");
                var newMaterial = new Material(opticSightShader);
                newMaterial.CopyPropertiesFromMaterial(lensRenderer.material);

                lensRenderer.material = newMaterial;
            }

            return true;
        }
    }

    public class Proxy_ProceduralWeaponAnimation
    {
        private static TypedFieldInfo<ProceduralWeaponAnimation, FirearmController> __firearmController = new("_firearmController");
        private static TypedFieldInfo<ProceduralWeaponAnimation, GInterface200> __firearmAnimationData = new("_firearmAnimationData");
        private static TypedFieldInfo<ProceduralWeaponAnimation, bool> __isAiming = new("_isAiming");
        private static TypedFieldInfo<ProceduralWeaponAnimation, int> __pose = new("_pose");

        public ProceduralWeaponAnimation __instance;

        public FirearmController _firearmController { get { return __firearmController.Get(__instance); } set { __firearmController.Set(__instance, value); } }
        public GInterface200 _firearmAnimationData { get { return __firearmAnimationData.Get(__instance); } set { __firearmAnimationData.Set(__instance, value); } }
        public bool _isAiming { get { return __isAiming.Get(__instance); } set { __isAiming.Set(__instance, value); } }
        public int _pose { get { return __pose.Get(__instance); } set { __pose.Set(__instance, value); } }
    }

    public class Patch_PWA_method_0 : ModulePatch
    {
        private static Proxy_ProceduralWeaponAnimation __instance__ = new();

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ProceduralWeaponAnimation), nameof(ProceduralWeaponAnimation.method_0));
        }

        [PatchPrefix]
        private static bool PatchPrefix(ProceduralWeaponAnimation __instance, int fov)
        {
            __instance__.__instance = __instance;

			if (__instance.PointOfView == EPointOfView.FirstPerson && __instance__._firearmAnimationData != null)
			{
				if (__instance.AimIndex < __instance.ScopeAimTransforms.Count && !__instance__._firearmAnimationData.MouseLookControl)
				{
					float num = __instance.Single_2;
					if (__instance.IsAiming)
					{
						// num = (__instance.CurrentScope.IsOptic ? 35f : (__instance.Single_2 - 15f));
					}
					// TODO when is this called?
					CameraClass.Instance.SetFov(num, 1f, !__instance__._isAiming);
					Logger.LogWarning($"Patch_PWA_method_0: _isAiming: {__instance__._isAiming}, fov: {num}");
				}
				__instance.method_1();
				return false;
			}

            __instance__.__instance = null;
            return false;
        }
    }

    public class Patch_PWA_method_23 : ModulePatch
    {
        private static Proxy_ProceduralWeaponAnimation __instance__ = new();

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ProceduralWeaponAnimation), nameof(ProceduralWeaponAnimation.method_23));
        }

        [PatchPrefix]
        private static bool PatchPrefix(ProceduralWeaponAnimation __instance, bool forced = false)
        {
            __instance__.__instance = __instance;

			__instance.UpdateTacticalReload();
			__instance.method_17();
			if (__instance.FirstPersonPointOfView)
			{
				if (!__instance.Sprint && __instance.AimIndex < __instance.ScopeAimTransforms.Count)
				{
					// float num = (__instance.IsAiming ? (__instance.CurrentScope.IsOptic ? 35f : (__instance.Single_2 - 15f)) : __instance.Single_2);
                    float num = __instance.Single_2;
					if (__instance__._firearmAnimationData != null && !__instance__._firearmAnimationData.MouseLookControl)
					{
						var player = new TypedFieldInfo<FirearmController, Player>("_player").Get(__instance__._firearmController);
						(num, var ribcageScale) = Patch_PwaWeaponParamsPatch.CalculateTargetCamera(player, __instance__._isAiming);
						CameraClass.Instance.SetFov(num, 1f, !__instance__._isAiming);
						player.RibcageScaleCurrentTarget = ribcageScale;
						// player.RibcageScaleCurrent = ribcageScale;
						// player.CalculateScaleValueByFov(num);
						// player.SetCompensationScale(false);
						Logger.LogWarning($"Patch_PWA_method_23: _isAiming: {__instance__._isAiming}: fov: {num}");
					}
				}
				__instance.method_1();
			}
			__instance.Shootingg.Pose = __instance.Pose;
			__instance.Shootingg.CurrentRecoilEffect.HandRotationRecoilEffect.Intensity = __instance.IntensityByAiming;
			__instance.Breath.Intensity = __instance.IntensityByPoseLevel * __instance.IntensityByAiming;
			__instance.UpdateSwayFactors();
			__instance.Breath.IsAiming = __instance.IsAiming;
			__instance.HandShakeEffector.IsAiming = __instance.IsAiming;
			__instance.HandsContainer.HandsRotation.InputIntensity = (__instance.HandsContainer.HandsPosition.InputIntensity = __instance.IntensityByAiming * __instance.IntensityByAiming);
			__instance.TurnAway.IsInPronePose = __instance__._pose == 0;
			__instance.Walk.AdjustPose();

            __instance__.__instance = null;
            return false;
        }
    }

    public class Proxy_Player
    {
        private TypedFieldInfo<Player, bool> __cachedMouseLookControl = new("_cachedMouseLookControl");
        private TypedFieldInfo<Player, bool> __mouseLookControl = new("_mouseLookControl");
        private TypedFieldInfo<Player, float> __horizontal = new("_horizontal");
        private TypedFieldInfo<Player, float> __vertical = new("_vertical");
        private TypedFieldInfo<Player, bool> __setResetedLookNextFrame = new("_setResetedLookNextFrame");
        private TypedFieldInfo<Player, bool> __isResettingLook = new("_isResettingLook");
        private TypedFieldInfo<Player, bool> __resetLook = new("_resetLook");
        private TypedFieldInfo<Player, bool> __isLooking = new("_isLooking");

        public Player __instance;

        public bool _cachedMouseLookControl { get { return __cachedMouseLookControl.Get(__instance); } set { __cachedMouseLookControl.Set(__instance, value); } }
        public bool _mouseLookControl { get { return __mouseLookControl.Get(__instance); } set { __mouseLookControl.Set(__instance, value); } }
        public float _horizontal { get { return __horizontal.Get(__instance); } set { __horizontal.Set(__instance, value); } }
        public float _vertical { get { return __vertical.Get(__instance); } set { __vertical.Set(__instance, value); } }
        public bool _setResetedLookNextFrame { get { return __setResetedLookNextFrame.Get(__instance); } set { __setResetedLookNextFrame.Set(__instance, value); } }
        public bool _isResettingLook { get { return __isResettingLook.Get(__instance); } set { __isResettingLook.Set(__instance, value); } }
        public bool _resetLook { get { return __resetLook.Get(__instance); } set { __resetLook.Set(__instance, value); } }
        public bool _isLooking { get { return __isLooking.Get(__instance); } set { __isLooking.Set(__instance, value); } }
    }

    public class Patch_Player_Look : ModulePatch
    {
        private static Proxy_Player __instance__ = new();

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(Player), nameof(Player.Look));
        }

        [PatchPrefix]
        private static bool PatchPrefix(Player __instance, float deltaLookY, float deltaLookX, bool withReturn = true)
        {
            __instance__.__instance = __instance;

			bool flag = __instance.HandsController != null && __instance.HandsController.IsAiming && !__instance.IsAI;
			EFTHardSettings instance = EFTHardSettings.Instance;
			Vector2 vector = instance.MOUSE_LOOK_HORIZONTAL_LIMIT;
			Vector2 mouse_LOOK_VERTICAL_LIMIT = instance.MOUSE_LOOK_VERTICAL_LIMIT;
			if (flag)
			{
				if (__instance__._cachedMouseLookControl != __instance__._mouseLookControl)
				{
					__instance__._cachedMouseLookControl = __instance__._mouseLookControl;
					int value = Singleton<SharedGameSettingsClass>.Instance.Game.Settings.FieldOfView.Value;
					// float num = ((!__instance__._mouseLookControl) ? (__instance.ProceduralWeaponAnimation.CurrentScope.IsOptic ? 35f : ((float)value - 15f)) : ((float)value));
					float num = value;
					(num, var ribcageScale) = Patch_PwaWeaponParamsPatch.CalculateTargetCamera(__instance, !__instance__._mouseLookControl);
					CameraClass.Instance.SetFov(num, 1f, true);
					__instance.RibcageScaleCurrentTarget = ribcageScale;
					// __instance.RibcageScaleCurrent = ribcageScale;
					// __instance.CalculateScaleValueByFov(num);
					// __instance.SetCompensationScale(false);
					Logger.LogWarning($"Patch_Player_Look: _mouseLookControl: {__instance__._mouseLookControl}: fov: {num}");
				}
				vector *= instance.MOUSE_LOOK_LIMIT_IN_AIMING_COEF;
			}
			Vector3 eulerAngles = __instance.ProceduralWeaponAnimation.HandsContainer.CameraTransform.eulerAngles;
			if (eulerAngles.x >= 50f && eulerAngles.x <= 90f && __instance.MovementContext.IsSprintEnabled)
			{
				mouse_LOOK_VERTICAL_LIMIT.y = 0f;
			}
			__instance__._horizontal = Mathf.Clamp(__instance__._horizontal - deltaLookY, vector.x, vector.y);
			__instance__._vertical = Mathf.Clamp(__instance__._vertical + deltaLookX, mouse_LOOK_VERTICAL_LIMIT.x, mouse_LOOK_VERTICAL_LIMIT.y);
			float num2 = ((__instance__._vertical > 0f) ? (__instance__._vertical * (1f - __instance__._horizontal / vector.y * (__instance__._horizontal / vector.y))) : __instance__._vertical);
			if (__instance__._setResetedLookNextFrame)
			{
				__instance__._isResettingLook = false;
				__instance__._setResetedLookNextFrame = false;
			}
			if (__instance__._resetLook)
			{
				__instance__._mouseLookControl = false;
				__instance__._resetLook = false;
				__instance__._isResettingLook = true;
				deltaLookY = 0f;
				deltaLookX = 0f;
			}
			if (Math.Abs(deltaLookY) >= 1E-45f && Math.Abs(deltaLookX) >= 1E-45f)
			{
				__instance__._mouseLookControl = true;
			}
			if (!__instance__._mouseLookControl && withReturn)
			{
				if (Mathf.Abs(__instance__._horizontal) > 0.01f)
				{
					__instance__._horizontal = Mathf.Lerp(__instance__._horizontal, 0f, Time.deltaTime * 15f);
				}
				else
				{
					__instance__._horizontal = 0f;
				}
				if (Mathf.Abs(__instance__._vertical) > 0.01f)
				{
					__instance__._vertical = Mathf.Lerp(__instance__._vertical, 0f, Time.deltaTime * 15f);
				}
				else
				{
					__instance__._vertical = 0f;
				}
			}
			if (!__instance__._isResettingLook && __instance__._horizontal != 0f && __instance__._vertical != 0f)
			{
				__instance__._isLooking = true;
			}
			else
			{
				__instance__._isLooking = false;
			}
			if (__instance__._horizontal == 0f && __instance__._vertical == 0f)
			{
				__instance__._setResetedLookNextFrame = true;
			}
			__instance.HeadRotation = new Vector3(num2, __instance__._horizontal, 0f);
			__instance.ProceduralWeaponAnimation.SetHeadRotation(__instance.HeadRotation);

            __instance__.__instance = null;
            return false;
        }
    }
}
