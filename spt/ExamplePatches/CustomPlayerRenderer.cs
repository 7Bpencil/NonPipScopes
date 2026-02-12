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
				CameraEvent.BeforeGBuffer,
			];
			_lightRenderTimes =
			[
				LightEvent.BeforeShadowMap,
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
		}

		public void SwitchRenderTime()
		{
			// var camera = CameraClass.Instance.Camera;
			// camera.RemoveCommandBuffer(_renderTime, _commandBuffer);

			// var typesCount = 25;
			// _renderTime = (CameraEvent)((int)(_renderTime + 1) % typesCount);

			// camera.AddCommandBuffer(_renderTime, _commandBuffer);

			// Plugin.Instance.LoggerInstance.LogWarning(_renderTime);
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
				var view = camera.worldToCameraMatrix;
				var proj = Matrix4x4.Perspective(fovData.BaseFOV, camera.aspect, camera.nearClipPlane, camera.farClipPlane);
				_commandBuffer.SetViewProjectionMatrices(view, proj);
			}
			else
			{
				var view = camera.worldToCameraMatrix;
				var proj = camera.projectionMatrix;
				_commandBuffer.SetViewProjectionMatrices(view, proj);
			}

	        var handsRoot = _player.PlayerBody.BodySkins[EBodyModelPart.Hands];
	        var feetRoot = _player.PlayerBody.BodySkins[EBodyModelPart.Feet];
			DrawSkinnedMeshes(handsRoot);
			DrawSkinnedMeshes(feetRoot);

            var firearmController = _player.HandsController as FirearmController;
			if (firearmController)
			{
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
						if (!meshRenderer)
						{
							// this one actually happens pretty often for some reason
							logger.LogWarning("null mesh renderer");
							continue;
						}
						if (!meshRenderer.enabled)
						{
							continue;
						}
						if (!meshRenderer.gameObject.activeInHierarchy)
						{
							continue;
						}

						var materials = meshRenderer.materials;
						if (materials == null)
						{
							logger.LogWarning("mesh has no materials");
							continue;
						}

						// TODO we also need prevLocalToWorldMatrix
						// var matrix = meshRenderer.localToWorldMatrix;
						// var meshFilter = meshRenderer.GetComponent<MeshFilter>();
						for (var i = 0; i < materials.Length; i++)
						{
							// var rp = new RenderParams(materials[i]);
							// Graphics.RenderMesh(rp, meshFilter.mesh, i, matrix);
							_commandBuffer.DrawRenderer(meshRenderer, materials[i], i);
						}
					}
	            }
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
