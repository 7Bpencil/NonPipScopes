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
            return AccessTools.Method(typeof(ProceduralWeaponAnimation), nameof(ProceduralWeaponAnimation.method_23));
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

            var cullingMask = camera.cullingMask;
            var playerLayer = LayerMask.NameToLayer("Player");
            if (Helpers.LayerMaskContains(cullingMask, playerLayer)) {
                camera.cullingMask = Helpers.RemoveLayer(cullingMask, playerLayer);
            }

            var playerGO = player.gameObject;
            if (!playerGO.TryGetComponent<CustomPlayerRenderer>(out var playerRenderer))
            {
                plugin.LoggerInstance.LogWarning("setup CustomPlayerRenderer");
                playerRenderer = playerGO.AddComponent<CustomPlayerRenderer>();
                playerRenderer.Init(player);
            }
            playerRenderer.ClearBackLensMask();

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

                    // TODO disable camera
                    var opticCamera = CameraClass.Instance.OpticCameraManager.Camera;
                    // opticCamera.fieldOfView = baseFov;
                    opticCamera.cullingMask = 0;
                    // opticCamera.gameObject.SetActive(false);

                    // var layers = new List<string>()
                    // {
                    //     "Default",
                    //     "TransparentFX",
                    //     "Ignore Raycast",
                    //     "",
                    //     "Water",
                    //     "UI",
                    //     "",
                    //     "",
                    //     "Player",
                    //     "DoorLowPolyCollider",
                    //     "PlayerCollisionTest",
                    //     "Terrain",
                    //     "HighPolyCollider",
                    //     "Triggers",
                    //     "DisablerCullingObject",
                    //     "Loot",
                    //     "HitCollider",
                    //     "PlayerRenderers",
                    //     "LowPolyCollider",
                    //     "Weapon Preview",
                    //     "Shells",
                    //     "CullingMask",
                    //     "Interactive",
                    //     "Deadbody",
                    //     "RainDrops",
                    //     "Menu Environment",
                    //     "Foliage",
                    //     "PlayerSpiritAura",
                    //     "Sky",
                    //     "LevelBorder",
                    //     "TransparentCollider",
                    //     "Grass",
                    // }

                    // var layers = Helpers.GetAllLayers();
                    // Logger.LogWarning("Layers start");
                    // foreach (var layer in layers)
                    // {
                    //     Logger.LogWarning(layer);
                    // }
                    // Logger.LogWarning("Layers end");

                    playerRenderer.SwitchRenderTime();

                    var scope = pwa.CurrentScope.ScopePrefabCache;
                    var opticSight = scope.CurrentModOpticSight;
                    var backLensTransform = opticSight.transform.FindChild("backLens");
                    var backLensMaskTransform = opticSight.transform.FindChild("backLensMask");
                    if (backLensTransform && !backLensMaskTransform) {
                        var backLensMaskGO = new GameObject("backLensMask", typeof(MeshFilter), typeof(MeshRenderer), typeof(BackLensMask));
                        var backLensMask = backLensMaskGO.GetComponent<BackLensMask>();
                        backLensMask.Init(backLensTransform);
                        backLensTransform.gameObject.SetActive(false);
                        playerRenderer.PushBackLensMask(backLensMask);
                    }
                    if (backLensMaskTransform)
                    {
                        var backLensMask = backLensMaskTransform.GetComponent<BackLensMask>();
                        playerRenderer.PushBackLensMask(backLensMask);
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

            fovManager.FovDataOption = new Option<FovData>(new FovData() {
                BaseFOV = baseFov,
                Zoom = zoom,
                ResultFOV = resultFov,
            });

            CameraClass.Instance.SetFov(resultFov, 1f, !pwa.IsAiming);
            player.CalculateScaleValueByFov(CameraClass.Instance.Fov);
            player.SetCompensationScale(false);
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

    public class Patch_ScopeMaskRenderer_method_8 : ModulePatch
    {
    	private static readonly int int_1 = Shader.PropertyToID("_Color");
    	private static readonly Color color_0 = Color.red;

        private static TypedFieldInfo<ScopeMaskRenderer, Material> _material_0;

        protected override MethodBase GetTargetMethod()
        {
            _material_0 = new TypedFieldInfo<ScopeMaskRenderer, Material>("material_0");
            return AccessTools.Method(typeof(ScopeMaskRenderer), nameof(ScopeMaskRenderer.method_8));
        }

        [PatchPrefix]
        private static bool PatchPrefix(ScopeMaskRenderer __instance, CommandBuffer buffer)
        {
            buffer.Clear();
			// var plugin = Plugin.Instance;
   //          var camera = CameraClass.Instance.Camera;

   //          var material_0 = _material_0.Get(__instance);

   //  		material_0.SetColor(int_1, color_0);
   //  		var opticSight_ = __instance.OpticSight_0;
   //  		var renderer = ((opticSight_ != null) ? opticSight_.LensRenderer : null);
   //  		if (renderer != null)
   //  		{
   //  			if (plugin.FovManager.FovDataOption.Some(out var fovData))
   //  			{
   //                  plugin.LoggerInstance.LogWarning("render");
   //  				var projOriginal = camera.projectionMatrix;
   //  				var projNew = Matrix4x4.Perspective(fovData.BaseFOV, camera.aspect, camera.nearClipPlane, camera.farClipPlane);
   //  				buffer.SetProjectionMatrix(projNew);
   //      			buffer.DrawRenderer(renderer, material_0, 0, 0);
   //  				buffer.SetProjectionMatrix(projOriginal);
   //  			}
   //  			else
   //  			{
   //      			buffer.DrawRenderer(renderer, material_0, 0, 0);
   //  			}
   //  		}

			return false;
        }
    }

    public class Patch_OpticRetrice_OnPreCull : ModulePatch
    {
		private static TypedFieldInfo<OpticRetrice, CommandBuffer> _commandBuffer_0;

        protected override MethodBase GetTargetMethod()
        {
            _commandBuffer_0 = new TypedFieldInfo<OpticRetrice, CommandBuffer>("commandBuffer_0");
            return AccessTools.Method(typeof(OpticRetrice), nameof(OpticRetrice.OnPreCull));
        }

        [PatchPrefix]
        private static bool PatchPrefix(OpticRetrice __instance)
        {
            var commandBuffer_0 = _commandBuffer_0.Get(__instance);
            commandBuffer_0.Clear();
            return false;
        }
    }

    public class Patch_OpticRetrice_method_0 : ModulePatch
    {
		private static TypedFieldInfo<OpticRetrice, CommandBuffer> _commandBuffer_0;
		private static TypedFieldInfo<OpticRetrice, Camera> _camera_0;
		private static TypedFieldInfo<OpticRetrice, CameraEvent> _cameraEvent;

        protected override MethodBase GetTargetMethod()
        {
            _commandBuffer_0 = new TypedFieldInfo<OpticRetrice, CommandBuffer>("commandBuffer_0");
            _camera_0 = new TypedFieldInfo<OpticRetrice, Camera>("camera_0");
            _cameraEvent = new TypedFieldInfo<OpticRetrice, CameraEvent>("_cameraEvent");
            return AccessTools.Method(typeof(OpticRetrice), nameof(OpticRetrice.method_0));
        }

        [PatchPostfix]
        private static void PatchPostfix(OpticRetrice __instance)
        {
            var camera_0 = _camera_0.Get(__instance);
            var cameraEvent = _cameraEvent.Get(__instance);
            var commandBuffer_0 = _commandBuffer_0.Get(__instance);
			camera_0.RemoveCommandBuffer(cameraEvent, commandBuffer_0);
        }
    }

    public class Patch_GClass3982_method_6 : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(GClass3982), nameof(GClass3982.method_6));
        }

        [PatchPrefix]
        private static bool PatchPrefix(GClass3982 __instance, bool add)
        {
            return false;
        }
    }

    public class Patch_GClass3982_method_2 : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(GClass3982), nameof(GClass3982.method_2));
        }

        [PatchPrefix]
        private static bool PatchPrefix(GClass3982 __instance)
        {
    		__instance.CommandBuffer_0.Clear();
            return false;
        }
    }

}
