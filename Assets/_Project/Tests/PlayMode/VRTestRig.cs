using System.Collections;
using NUnit.Framework;
using Project.Core;
using Project.FS.XR;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Project.Tests
{
    /// <summary>
    /// Scripted fake XR input for PlayMode tests: the game scene in VR mode (no headset in batch mode), the head's
    /// TrackedPoseDriver switched off so the test writes the head pose itself (exactly what tracking would write),
    /// and the controller transforms driven the same way.
    /// </summary>
    internal static class VRTestRig
    {
        public static VRBodyController Body => PlayerModeController.Instance != null ? PlayerModeController.Instance.VRBody : null;
        public static XROrigin Origin => Body != null ? Body.Origin : null;
        public static Transform Head => Body != null ? Body.Head : null;

        public static IEnumerator Load(string scenario, TrainingMode mode = TrainingMode.Guided)
        {
            PlayerModeController.Override = StartupPlatform.VR;
            GameSession.PendingScenario = scenario;
            GameSession.Mode = mode;
            GameSession.PendingDemoTask = null;
            SceneManager.LoadScene("FireBuilding");
            yield return null;
            foreach (var an in Object.FindObjectsByType<Animator>()) an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var sk in Object.FindObjectsByType<SkinnedMeshRenderer>()) sk.updateWhenOffscreen = true;
            Assert.IsTrue(PlayerLocator.IsVR, "VR mode expected");
            Assert.IsNotNull(Body, "VRBodyController missing on the XR Origin");
            TakeOverTracking();
            SetHead(new Vector3(0f, 1.65f, 0f), Vector3.zero);
            yield return null;
        }

        public static void TakeOverTracking()
        {
            foreach (var tpd in Object.FindObjectsByType<UnityEngine.InputSystem.XR.TrackedPoseDriver>()) tpd.enabled = false;
        }

        public static void SetHead(Vector3 localPos, Vector3 euler)
        {
            Head.localPosition = localPos;
            Head.localRotation = Quaternion.Euler(euler);
        }

        public static void Cleanup()
        {
            PlayerModeController.Override = null;
            Time.timeScale = 1f;
        }

        public static IEnumerator Wait(float seconds)
        {
            float t = 0f;
            while (t < seconds) { t += Time.deltaTime; yield return null; }
        }

        public static IEnumerator Until(System.Func<bool> c, float seconds)
        {
            float t = 0f;
            while (t < seconds && !c()) { t += Time.deltaTime; yield return null; }
        }

        /// <summary>Floor height under a point (ignores the player, NPCs and triggers).</summary>
        public static float FloorUnder(Vector3 p)
        {
            var hits = Physics.RaycastAll(p + Vector3.up * 0.5f, Vector3.down, 4f, Body.EnvironmentMask, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(Body.transform)) continue;
                var rb = h.collider.attachedRigidbody;
                if (rb != null && !rb.isKinematic) continue;
                if (h.point.y > best && h.point.y <= p.y + 0.4f) best = h.point.y;
            }
            return best;
        }
    }
}
