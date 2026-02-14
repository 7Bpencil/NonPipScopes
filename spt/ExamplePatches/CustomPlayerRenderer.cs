using BepInEx.Logging;
using EFT;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static EFT.Player;

namespace NonPipScopes.ExamplePatches
{
	public class CustomPlayerRenderer : MonoBehaviour
	{
		private CameraEvent[] _cameraRenderTimes;
		private LightEvent[] _lightRenderTimes;
		private CommandBuffer _commandBuffer;
		private Player _player;
		private Option<BackLensMask> _backLensMaskOption;

		public void ClearBackLensMask()
		{
			_backLensMaskOption = default;
		}

		public void PushBackLensMask(BackLensMask mask)
		{
			_backLensMaskOption = new Option<BackLensMask>(mask);
		}

		public void Init(Player player)
		{
			// var logger = Plugin.Instance.LoggerInstance;
			// {
			// 	logger.LogWarning($"{(int)CameraEvent.BeforeDepthTexture} BeforeDepthTexture");
			// 	logger.LogWarning($"{(int)CameraEvent.AfterDepthTexture} AfterDepthTexture");
			// 	logger.LogWarning($"{(int)CameraEvent.BeforeDepthNormalsTexture} BeforeDepthNormalsTexture");
			// 	logger.LogWarning($"{(int)CameraEvent.AfterDepthNormalsTexture} AfterDepthNormalsTexture");
			// 	logger.LogWarning($"{(int)CameraEvent.BeforeGBuffer} BeforeGBuffer");
			// 	logger.LogWarning($"{(int)CameraEvent.AfterGBuffer} AfterGBuffer");
			// 	logger.LogWarning($"{(int)CameraEvent.BeforeLighting} BeforeLighting");
			// 	logger.LogWarning($"{(int)CameraEvent.AfterLighting} AfterLighting");
			// 	logger.LogWarning($"{(int)CameraEvent.BeforeFinalPass} BeforeFinalPass");
			// 	logger.LogWarning($"{(int)CameraEvent.AfterFinalPass} AfterFinalPass");
			// 	logger.LogWarning($"{(int)CameraEvent.BeforeForwardOpaque} BeforeForwardOpaque");
			// 	logger.LogWarning($"{(int)CameraEvent.AfterForwardOpaque} AfterForwardOpaque");
			// 	logger.LogWarning($"{(int)CameraEvent.BeforeImageEffectsOpaque} BeforeImageEffectsOpaque");
			// 	logger.LogWarning($"{(int)CameraEvent.AfterImageEffectsOpaque} AfterImageEffectsOpaque");
			// 	logger.LogWarning($"{(int)CameraEvent.BeforeSkybox} BeforeSkybox");
			// 	logger.LogWarning($"{(int)CameraEvent.AfterSkybox} AfterSkybox");
			// 	logger.LogWarning($"{(int)CameraEvent.BeforeForwardAlpha} BeforeForwardAlpha");
			// 	logger.LogWarning($"{(int)CameraEvent.AfterForwardAlpha} AfterForwardAlpha");
			// 	logger.LogWarning($"{(int)CameraEvent.BeforeImageEffects} BeforeImageEffects");
			// 	logger.LogWarning($"{(int)CameraEvent.AfterImageEffects} AfterImageEffects");
			// 	logger.LogWarning($"{(int)CameraEvent.AfterEverything} AfterEverything");
			// 	logger.LogWarning($"{(int)CameraEvent.BeforeReflections} BeforeReflections");
			// 	logger.LogWarning($"{(int)CameraEvent.AfterReflections} AfterReflections");
			// 	logger.LogWarning($"{(int)CameraEvent.BeforeHaloAndLensFlares} BeforeHaloAndLensFlares");
			// 	logger.LogWarning($"{(int)CameraEvent.AfterHaloAndLensFlares} AfterHaloAndLensFlares");
			// }
			// AfterImageEffectsOpaque
			// BeforeForwardAlpha
			// BeforeHaloAndLensFlares

			_cameraRenderTimes =
			[
				CameraEvent.BeforeForwardAlpha,
			];
			_lightRenderTimes =
			[
				// LightEvent.BeforeShadowMap,
			];
			_commandBuffer = new CommandBuffer();
			_commandBuffer.name = "CustomPlayerRenderer";
			_player = player;

			var camera = CameraClass.Instance.Camera;
			foreach (var renderTime in _cameraRenderTimes)
			{
				camera.AddCommandBuffer(renderTime, _commandBuffer);
			}
			var light = RenderSettings.sun;
			if (light)
			{
				foreach (var renderTime in _lightRenderTimes)
				{
					light.AddCommandBuffer(renderTime, _commandBuffer);
				}
			}
			Camera.onPreCull += FillBuffers;
			// Camera.onPreCull += PreCull;
			// Camera.onPreRender += PreRender;
		}


		public void SwitchRenderTime()
		{
			// var camera = CameraClass.Instance.Camera;
			// camera.RemoveCommandBuffer(_cameraRenderTimes[0], _commandBuffer);

			// var typesCount = 25;
			// _cameraRenderTimes[0] = (CameraEvent)((int)(_cameraRenderTimes[0] + 1) % typesCount);

			// camera.AddCommandBuffer(_cameraRenderTimes[0], _commandBuffer);

			// Plugin.Instance.LoggerInstance.LogWarning(_cameraRenderTimes[0]);
		}

		public void FillBuffers(Camera camera)
		{
			if (camera != CameraClass.Instance.Camera)
			{
				return;
			}

			var plugin = Plugin.Instance;
			var logger = plugin.LoggerInstance;

			_commandBuffer.Clear();

			// TODO work on lighting/shadows
			if (plugin.FovManager.FovDataOption.Some(out var fovData))
			{
				var proj = Matrix4x4.Perspective(fovData.BaseFOV, camera.aspect, camera.nearClipPlane, camera.farClipPlane);
				_commandBuffer.SetProjectionMatrix(proj);
			}

			if (_backLensMaskOption.Some(out var backLensMask))
			{
				var meshRenderer = backLensMask.GetMeshRenderer();
				DrawRenderer(meshRenderer, logger);
			}

	        var handsRoot = _player.PlayerBody.BodySkins[EBodyModelPart.Hands];
	        var feetRoot = _player.PlayerBody.BodySkins[EBodyModelPart.Feet];
			DrawSkinnedMeshes(handsRoot);
			DrawSkinnedMeshes(feetRoot); // TODO feet meshes have LODs

            var firearmController = _player.HandsController as FirearmController;
			if (!firearmController)
			{
				return;
			}

			// var depthOnlyShader = Plugin.Instance.DepthOnlyShader;
            var weaponRoot = firearmController.ControllerGameObject;
            foreach (var lodGroup in weaponRoot.GetComponentsInChildren<LODGroup>())
			{
				var lods = lodGroup.GetLODs();
				if (lods == null)
				{
					logger.LogWarning("null lods");
					continue;
				}
				if (lods.Length < 1)
				{
					logger.LogWarning("empty lods");
					continue;
				}

				var firstLOD = lodGroup.GetLODs()[0];
				if (firstLOD.renderers == null)
				{
					logger.LogWarning("lod has no renderers");
					continue;
				}

				foreach (var meshRenderer in firstLOD.renderers)
				{
					DrawRenderer(meshRenderer, logger);
				}
            }
		}

		private void PreCull(Camera other)
		{
            var opticCamera = CameraClass.Instance.OpticCameraManager.Camera;
			if (opticCamera)
			{
				// opticCamera.RemoveAllCommandBuffers();
				// PrintBuffers(opticCamera);
			}

			var camera = CameraClass.Instance.Camera;
			if (camera)
			{
				// camera.RemoveAllCommandBuffers();
				// PrintBuffers(camera);
			}
		}

		private void PreRender(Camera other)
		{
            var opticCamera = CameraClass.Instance.OpticCameraManager.Camera;
			if (opticCamera)
			{
				// opticCamera.RemoveAllCommandBuffers();
				// PrintBuffers(opticCamera);
			}

			var camera = CameraClass.Instance.Camera;
			if (camera)
			{
				// camera.RemoveAllCommandBuffers();
				// camera.RemoveCommandBuffers(CameraEvent.BeforeImageEffects);

				// camera.RemoveCommandBuffers(CameraEvent.BeforeGBuffer);
				// camera.RemoveCommandBuffers(CameraEvent.BeforeLighting);
				// camera.RemoveCommandBuffers(CameraEvent.AfterForwardOpaque);
				// camera.RemoveCommandBuffers(CameraEvent.BeforeImageEffectsOpaque);
				// camera.RemoveCommandBuffers(CameraEvent.AfterImageEffectsOpaque);
				// camera.RemoveCommandBuffers(CameraEvent.AfterSkybox);
				// camera.RemoveCommandBuffers(CameraEvent.BeforeForwardAlpha);
				// camera.RemoveCommandBuffers(CameraEvent.AfterForwardAlpha);
				// camera.RemoveCommandBuffers(CameraEvent.BeforeImageEffects);
				// camera.RemoveCommandBuffers(CameraEvent.AfterEverything);
				// camera.RemoveCommandBuffers(CameraEvent.BeforeReflections);

				// PrintBuffers(camera);
			}
		}

		private void PrintBuffers(Camera camera)
		{
			var logger = Plugin.Instance.LoggerInstance;

			logger.LogWarning($"Buffers Start: {camera.gameObject.name}");
			for (var i = 0; i < 25; i++)
			{
				var cameraEvent = (CameraEvent)i;
				var buffers = camera.GetCommandBuffers(cameraEvent);
				foreach (var buffer in buffers)
				{
					logger.LogWarning($"{cameraEvent}: {buffer.name}");
				}
			}
			logger.LogWarning("Buffers End");
		}

// Buffers Start
// [Warning:NonPipScopes] BeforeGBuffer: Scope Mask
// [Warning:NonPipScopes] BeforeLighting: Deferred Ambient Occlusion
// [Warning:NonPipScopes] BeforeLighting: SSAO Mask
// [Warning:NonPipScopes] BeforeLighting: Deferred decals Static
// [Warning:NonPipScopes] BeforeLighting: Deferred decals Dynamic
// [Warning:NonPipScopes] AfterForwardOpaque: CopyCameraSSAA_AfterForwardOpaque
// [Warning:NonPipScopes] BeforeImageEffectsOpaque: Opaque Only Post-processing
// [Warning:NonPipScopes] BeforeImageEffectsOpaque: Render Distort Values
// [Warning:NonPipScopes] AfterImageEffectsOpaque: HighLight
// [Warning:NonPipScopes] AfterImageEffectsOpaque: ClearStencil For AreaLight
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (2)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: AreaLight (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (4)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (5)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: AreaLight (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (3)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (4)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (5)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (6)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (2)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (7)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (8)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (9)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (2)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: AreaLight (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (2)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: AreaLight (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (2)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: AreaLight (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (2)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: AreaLight (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: AreaLight (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: AreaLight (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (2)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: AreaLight (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: AreaLight (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: AreaLight (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: AreaLight (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (4)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: AreaLight (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (2)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: AreaLight (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (2)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: AreaLight (1)
// [Warning:NonPipScopes] AfterImageEffectsOpaque: MainAreaNew (1)
// [Warning:NonPipScopes] AfterSkybox: CopyCameraSSAA_AfterForwardOpaque
// [Warning:NonPipScopes] BeforeForwardAlpha: CopyGBuffer0CB
// [Warning:NonPipScopes] AfterForwardAlpha: CopyCameraSSAA_ForwardAlpha
// [Warning:NonPipScopes] AfterForwardAlpha: Thermal Vision+01
// [Warning:NonPipScopes] AfterForwardAlpha: FlareRenderer-FPS Camera
// [Warning:NonPipScopes] BeforeImageEffects: Post-processing
// [Warning:NonPipScopes] AfterEverything: VRamInfoObtainer
// [Warning:NonPipScopes] BeforeReflections: Deferred Ambient Occlusion
// [Warning:NonPipScopes] BeforeReflections: Static decals begin
// [Warning:NonPipScopes] BeforeReflections: Static decals end
// [Warning:NonPipScopes] Buffers End
//
		private void DrawRenderer(Renderer renderer, ManualLogSource logger)
		{
			if (!renderer)
			{
				// this one actually happens pretty often for some reason
				logger.LogWarning("null mesh renderer");
				return;
			}
			if (!renderer.enabled)
			{
				return;
			}
			if (!renderer.gameObject.activeInHierarchy)
			{
				return;
			}

			var materials = renderer.materials;
			if (materials == null)
			{
				logger.LogWarning("mesh has no materials");
				return;
			}

			for (var i = 0; i < materials.Length; i++)
			{
				_commandBuffer.DrawRenderer(renderer, materials[i], i);
			}
		}

		private void DrawSkinnedMeshes(Component meshesRoot)
		{
            foreach (var meshRenderer in meshesRoot.GetComponentsInChildren<SkinnedMeshRenderer>())
			{
				meshRenderer.forceMatrixRecalculationPerRender = true;
				for (var i = 0; i < meshRenderer.materials.Length; i++)
				{
					_commandBuffer.DrawRenderer(meshRenderer, meshRenderer.materials[i], i);
				}
            }
		}

		public void OnDestroy()
		{
			var camera = CameraClass.Instance.Camera;
			if (camera)
			{
				foreach (var renderTime in _cameraRenderTimes)
				{
					camera.RemoveCommandBuffer(renderTime, _commandBuffer);
				}
				Camera.onPreCull -= FillBuffers;
				// Camera.onPreCull -= PreCull;
				// Camera.onPreRender -= PreRender;
			}
			var light = RenderSettings.sun;
			if (light)
			{
				foreach (var renderTime in _lightRenderTimes)
				{
					light.RemoveCommandBuffer(renderTime, _commandBuffer);
				}
			}
			if (_commandBuffer != null)
			{
				_commandBuffer.Release();
	            _commandBuffer = null;
			}
		}

	}
}
