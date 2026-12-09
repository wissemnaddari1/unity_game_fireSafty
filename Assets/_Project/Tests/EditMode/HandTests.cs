using NUnit.Framework;
using Project.FS.XR;
using UnityEditor;
using UnityEngine;

namespace Project.Tests
{
    /// <summary>First-person hands: rigged models with finger joints whose fingers bend into the grab poses.</summary>
    public class HandTests
    {
        [Test]
        public void FirstPersonHands_AreRigged_AndFingersBend()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Player/PlayerRig.prefab");
            Assert.IsNotNull(prefab, "PlayerRig prefab missing");
            var rig = Object.Instantiate(prefab);
            try
            {
                var posers = rig.GetComponentsInChildren<HandPoser>(true);
                int fp = 0, vr = 0;
                foreach (var h in posers)
                {
                    if (h.GetComponentInParent<FirstPersonArms>(true) != null) fp++;
                    if (h.GetComponentInParent<VRHand>(true) != null) vr++;
                }
                Assert.AreEqual(2, fp, "left and right rigged hands expected on the first-person arms");
                Assert.AreEqual(2, vr, "left and right rigged VR hands expected");
                Assert.AreEqual(4, posers.Length);
                foreach (var h in posers)
                {
                    var smr = h.GetComponentInChildren<SkinnedMeshRenderer>(true);
                    Assert.IsNotNull(smr, h.name + ": no skinned hand mesh");
                    Assert.GreaterOrEqual(smr.bones.Length, 20, h.name + ": finger joints missing");
                    Assert.AreEqual(15, h.JointCount);
                    var tip = h.IndexTip;
                    Assert.IsNotNull(tip, h.name + ": no index fingertip");
                    Vector3 down = -h.Frame.up, wrist = h.Frame.position;
                    h.ApplyImmediate(HandPose.Open);
                    Vector3 open = tip.position;
                    Assert.Greater(Vector3.Dot((open - wrist).normalized, h.Frame.forward), 0.85f, h.name + ": open fingers must point along the forearm");
                    h.ApplyImmediate(HandPose.Grip);
                    Vector3 grip = tip.position;
                    // A closed finger wraps under the palm: the tip ends below the open position and well back.
                    Assert.Greater(Vector3.Dot(grip - open, down), 0.005f, h.name + ": the index finger must curl toward the palm side when gripping");
                    h.ApplyImmediate(HandPose.GripHandle);
                    Assert.Greater(Vector3.Dot(tip.position - open, down), 0.02f, h.name + ": half-closed fingers must be below the open hand");
                    h.ApplyImmediate(HandPose.Grip);
                    Assert.Less((grip - wrist).magnitude, (open - wrist).magnitude - 0.03f, h.name + ": grip must bring the fingertip back toward the palm");
                    h.ApplyImmediate(HandPose.Point);
                    Assert.Less((tip.position - open).magnitude, 0.01f, h.name + ": the index finger stays straight when pointing");
                }
            }
            finally { Object.DestroyImmediate(rig); }
        }
    }
}
