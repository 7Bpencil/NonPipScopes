using EFT;
using EFT.InventoryLogic;
using EFT.Animations;
using EFT.CameraControl;
using EFT.PostEffects;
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
using GPUInstancer;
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
    }

    // changes "HUD FOV", or how the player model is rendered
    public class Patch_Player_CalculateScaleValueByFov : ModulePatch
    {
        private static TypedFieldInfo<Player, float> _ribcageScaleCompensated;

        protected override MethodBase GetTargetMethod()
        {
            _ribcageScaleCompensated = new TypedFieldInfo<Player, float>("_ribcageScaleCompensated");
            return typeof(Player).GetMethod("CalculateScaleValueByFov");
        }

        [PatchPrefix]
        public static bool Prefix(Player __instance, ref float fov)
        {
            var scale = 1f;

            var fovManager = Plugin.Instance.FovManager;
            if (fovManager.FovDataOption.Some(out var fovData) && fovData.Zoom != 1f) {
                // scale = fovData.Zoom;
            }

            _ribcageScaleCompensated.Set(__instance, scale);

            return false;
        }
    }

    // reset camera zoom on weapon change and scope switch
    public class Patch_PwaWeaponParamsPatch : ModulePatch
    {
        private static TypedFieldInfo<FirearmController, Player> _playerField;
        private static TypedFieldInfo<ProceduralWeaponAnimation, FirearmController> _fcField;

        protected override MethodBase GetTargetMethod()
        {
            _playerField = new TypedFieldInfo<FirearmController, Player>("_player");
            _fcField = new TypedFieldInfo<ProceduralWeaponAnimation, FirearmController>("_firearmController");
            return typeof(EFT.Animations.ProceduralWeaponAnimation).GetMethod("method_23", BindingFlags.Instance | BindingFlags.Public);
        }

        [PatchPostfix]
        private static void PatchPostfix(ref EFT.Animations.ProceduralWeaponAnimation __instance)
        {
            var firearmController = _fcField.Get(__instance);
            if (!firearmController) {
                return;
            }

            var player = _playerField.Get(firearmController);
            if (player && player.IsYourPlayer)
            {
                ChangeMainCamFOV(player);
            }
        }

        public static void ChangeMainCamFOV(Player player)
        {
            var plugin = Plugin.Instance;
            var fovManager = plugin.FovManager;
            var camera = CameraClass.Instance.Camera;

            var pwa = player.ProceduralWeaponAnimation;
            var firearmController = player.HandsController as FirearmController;

            float baseFov = pwa.Single_2;
            float zoom = 1f;

            if (!plugin.CullingMaskOption.HasValue)
            {
                plugin.CullingMaskOption = new Option<int>(camera.cullingMask);
            }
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

                    var playerLayer = LayerMask.NameToLayer("Player");

                    var opticCamera = CameraClass.Instance.OpticCameraManager.Camera;
                    opticCamera.cullingMask = Helpers.RemoveLayer(opticCamera.cullingMask, playerLayer);
                    opticCamera.targetTexture = null;
                    opticCamera.depth = 0;

                    camera.cullingMask = Helpers.AddLayer(0, playerLayer);
                    camera.clearFlags = CameraClearFlags.Nothing;
                    camera.depth = 1;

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
            else
            {
                camera.cullingMask = plugin.CullingMaskOption.Value;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.depth = 1;
            }

            var resultFov = baseFov;
            if (zoom != 1) {
                var baseFovRad = baseFov * Mathf.Deg2Rad;
                var near = camera.nearClipPlane;
                var height = 2 * near * Mathf.Tan(baseFovRad * 0.5f);
                var resultFovRad = 2 * Mathf.Atan2(height, 2 * zoom * near);
                resultFov = resultFovRad * Mathf.Rad2Deg;
            }

            fovManager.FovDataOption = new Option<FovData>(new FovData() {
                BaseFOV = baseFov,
                Zoom = zoom,
                ResultFOV = resultFov,
            });

            CameraClass.Instance.SetFov(baseFov, 1f, !pwa.IsAiming);
            player.CalculateScaleValueByFov(CameraClass.Instance.Fov);
            player.SetCompensationScale(false);

            // var cullingMask = camera.cullingMask;
            // var playerLayer = LayerMask.NameToLayer("Player");
            // var onlyPlayerLayerMask = Helpers.AddLayer(0, playerLayer);

            // if (cullingMask != onlyPlayerLayerMask) {
            //     var clearFlags = camera.clearFlags;

            //     camera.cullingMask = onlyPlayerLayerMask;
            //     camera.clearFlags = CameraClearFlags.Depth;

            //     var worldCameraGO = new GameObject("WorldCamera", typeof(Camera));

            //     var worldCamera = worldCameraGO.GetComponent<Camera>();
            //     worldCamera.allowMSAA = camera.allowMSAA;
            //     worldCamera.cullingMask = Helpers.RemoveLayer(cullingMask, playerLayer);
            //     worldCamera.nearClipPlane = camera.nearClipPlane;
            //     worldCamera.fieldOfView = baseFov;
            //     worldCamera.depth = camera.depth - 1;
            //     worldCamera.clearFlags = clearFlags;
            //     worldCamera.depthTextureMode = camera.depthTextureMode;
            //     worldCamera.eventMask = camera.eventMask;

            //     var worldCameraTrasform = worldCameraGO.transform;
            //     worldCameraTrasform.SetParent(camera.transform);
            //     worldCameraTrasform.localPosition = Vector3.zero;
            //     worldCameraTrasform.localRotation = Quaternion.identity;

            //     Plugin.Instance.WorldCamera = worldCamera;
            // }

            // Plugin.Instance.ChangeWorldCameraFov(resultFov, 1);
        }
    }

    public class Patch_OpticSight_LensFade : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return typeof(OpticSight).GetMethod("LensFade", BindingFlags.Instance | BindingFlags.Public);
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

    public class Patch_GPUInstancerManager_smethod_1 : ModulePatch
    {
        private static TypedFieldInfo<GPUInstancerManager, RenderTexture> _motionVectorsRtOptic;
        private static TypedFieldInfo<GPUInstancerManager, RenderTexture> _motionVectorsRtDepthOptic;
        private static TypedFieldInfo<GPUInstancerManager, RenderTargetIdentifier[]> _mrtOptic;

        protected override MethodBase GetTargetMethod()
        {
            _motionVectorsRtOptic = new TypedFieldInfo<GPUInstancerManager, RenderTexture>("motionVectorsRtOptic");
            _motionVectorsRtDepthOptic = new TypedFieldInfo<GPUInstancerManager, RenderTexture>("motionVectorsRtDepthOptic");
            _mrtOptic = new TypedFieldInfo<GPUInstancerManager, RenderTargetIdentifier[]>("mrtOptic");

            return typeof(GPUInstancerManager).GetMethod("smethod_1", BindingFlags.Instance | BindingFlags.Public | BindingFlags.Static);
        }

        [PatchPrefix]
        public static bool PatchPrefix()
        {
            var motionVectorsRtOptic = _motionVectorsRtOptic.Get(null);
			if (motionVectorsRtOptic != null)
			{
				motionVectorsRtOptic.Release();
				global::UnityEngine.Object.DestroyImmediate(motionVectorsRtOptic);
			}
            motionVectorsRtOptic = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.RGHalf, RenderTextureReadWrite.Linear)
			{
				name = "GrassMotionVectorsOpticRT",
				useMipMap = false,
				antiAliasing = 1,
				wrapMode = TextureWrapMode.Clamp
			};
            _motionVectorsRtOptic.Set(null, motionVectorsRtOptic);

            var motionVectorsRtDepthOptic = _motionVectorsRtDepthOptic.Get(null);
			if (motionVectorsRtDepthOptic != null)
			{
				motionVectorsRtDepthOptic.Release();
				global::UnityEngine.Object.DestroyImmediate(motionVectorsRtDepthOptic);
			}
            motionVectorsRtDepthOptic = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear)
			{
				name = "GrassMotionVectorsDepthOpticRT",
				useMipMap = false,
				antiAliasing = 1,
				wrapMode = TextureWrapMode.Clamp
			};
            _motionVectorsRtDepthOptic.Set(null, motionVectorsRtDepthOptic);

			_mrtOptic.Set(null, new RenderTargetIdentifier[]
			{
				motionVectorsRtOptic,
				motionVectorsRtDepthOptic
			});
            return false;
        }
    }

    public class Patch_GPUInstancerManager_CreateMotionVectorsData : ModulePatch
    {
        private static TypedFieldInfo<GPUInstancerManager, CommandBuffer> _motionVectorsCb;
        private static TypedFieldInfo<GPUInstancerManager, CommandBuffer> _motionVectorsAfterCb;
        private static TypedFieldInfo<GPUInstancerManager, RenderTexture> _motionVectorsRt;
        private static TypedFieldInfo<GPUInstancerManager, RenderTexture> _motionVectorsRtDepth;
        private static TypedFieldInfo<GPUInstancerManager, RenderTargetIdentifier[]> _mrt;

        private static TypedFieldInfo<GPUInstancerManager, CommandBuffer> _motionVectorsCbOptic;
        private static TypedFieldInfo<GPUInstancerManager, CommandBuffer> _motionVectorsAfterCbOptic;
        private static TypedFieldInfo<GPUInstancerManager, RenderTexture> _motionVectorsRtOptic;
        private static TypedFieldInfo<GPUInstancerManager, RenderTexture> _motionVectorsRtDepthOptic;
        private static TypedFieldInfo<GPUInstancerManager, RenderTargetIdentifier[]> _mrtOptic;

        private static TypedFieldInfo<GPUInstancerManager, int> int_1;

        protected override MethodBase GetTargetMethod()
        {
            _motionVectorsCb = new TypedFieldInfo<GPUInstancerManager, CommandBuffer>("motionVectorsCb");
            _motionVectorsAfterCb = new TypedFieldInfo<GPUInstancerManager, CommandBuffer>("motionVectorsAfterCb");
            _motionVectorsRt = new TypedFieldInfo<GPUInstancerManager, RenderTexture>("motionVectorsRt");
            _motionVectorsRtDepth = new TypedFieldInfo<GPUInstancerManager, RenderTexture>("motionVectorsRtDepth");
            _mrt = new TypedFieldInfo<GPUInstancerManager, RenderTargetIdentifier[]>("mrt");

            _motionVectorsCbOptic = new TypedFieldInfo<GPUInstancerManager, CommandBuffer>("motionVectorsCbOptic");
            _motionVectorsAfterCbOptic = new TypedFieldInfo<GPUInstancerManager, CommandBuffer>("motionVectorsAfterCbOptic");
            _motionVectorsRtOptic = new TypedFieldInfo<GPUInstancerManager, RenderTexture>("motionVectorsRtOptic");
            _motionVectorsRtDepthOptic = new TypedFieldInfo<GPUInstancerManager, RenderTexture>("motionVectorsRtDepthOptic");
            _mrtOptic = new TypedFieldInfo<GPUInstancerManager, RenderTargetIdentifier[]>("mrtOptic");

            int_1 = new TypedFieldInfo<GPUInstancerManager, int>("int_1");

            return typeof(GPUInstancerManager).GetMethod("CreateMotionVectorsData", BindingFlags.Instance | BindingFlags.Public);
        }

        [PatchPrefix]
        public static bool PatchPrefix(ref GPUInstancerManager __instance)
		{
			__instance.DisposeMotionVectorsData();
			_motionVectorsCb.Set(__instance, new CommandBuffer
			{
				name = "MotionVectorsPASS"
			});
			_motionVectorsAfterCb.Set(__instance, new CommandBuffer
			{
				name = "MotionVectorsAfterPASS"
			});

            var motionVectorsRt = _motionVectorsRt.Get(__instance);
			if (motionVectorsRt != null)
			{
				motionVectorsRt.Release();
				global::UnityEngine.Object.DestroyImmediate(motionVectorsRt);
			}
			motionVectorsRt = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.RGHalf, RenderTextureReadWrite.Linear)
			{
				name = "GrassMotionVectorsRT",
				useMipMap = false,
				antiAliasing = 1,
				wrapMode = TextureWrapMode.Clamp
			};
            _motionVectorsRt.Set(__instance, motionVectorsRt);

            var motionVectorsRtDepth = _motionVectorsRtDepth.Get(__instance);
			if (motionVectorsRtDepth != null)
			{
				motionVectorsRtDepth.Release();
				global::UnityEngine.Object.DestroyImmediate(motionVectorsRtDepth);
			}
			motionVectorsRtDepth = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.RFloat)
			{
				name = "GrassMotionVectorsDepthRT",
				useMipMap = false,
				antiAliasing = 1,
				wrapMode = TextureWrapMode.Clamp
			};
            _motionVectorsRtDepth.Set(__instance, motionVectorsRtDepth);

			_mrt.Set(__instance, new RenderTargetIdentifier[]
			{
				motionVectorsRt,
				motionVectorsRtDepth
			});

			_motionVectorsCbOptic.Set(__instance, new CommandBuffer
			{
				name = "MotionVectorsOpticPASS"
			});
			_motionVectorsAfterCbOptic.Set(__instance, new CommandBuffer
			{
				name = "MotionVectorsAfterOpticPASS"
			});

            var motionVectorsRtOptic = _motionVectorsRtOptic.Get(__instance);
			if (motionVectorsRtOptic != null)
			{
				motionVectorsRtOptic.Release();
				global::UnityEngine.Object.DestroyImmediate(motionVectorsRtOptic);
			}
			motionVectorsRtOptic = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.RGHalf, RenderTextureReadWrite.Linear)
			{
				name = "GrassMotionVectorsOpticRT",
				useMipMap = false,
				antiAliasing = 1,
				wrapMode = TextureWrapMode.Clamp
			};
            _motionVectorsRtOptic.Set(__instance, motionVectorsRtOptic);

            var motionVectorsRtDepthOptic = _motionVectorsRtDepthOptic.Get(__instance);
			if (motionVectorsRtDepthOptic != null)
			{
				motionVectorsRtDepthOptic.Release();
				global::UnityEngine.Object.DestroyImmediate(motionVectorsRtDepthOptic);
			}
			motionVectorsRtDepthOptic = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear)
			{
				name = "GrassMotionVectorsDepthOpticRT",
				useMipMap = false,
				antiAliasing = 1,
				wrapMode = TextureWrapMode.Clamp
			};
            _motionVectorsRtDepthOptic.Set(__instance, motionVectorsRtDepthOptic);

			_mrtOptic.Set(__instance, new RenderTargetIdentifier[]
			{
				motionVectorsRtOptic,
				motionVectorsRtDepthOptic
			});
			Shader.SetGlobalFloat(int_1.Get(__instance), 1f);

            return false;
		}

    }

}
