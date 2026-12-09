using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;

namespace Project.FS.XR
{
    /// <summary>
    /// Hand target order. XRI ranks near targets by distance to their colliders, which ties at zero whenever the palm
    /// is inside several (pin inside the extinguisher head, lid handle on the kit, items packed in the open kit): ties
    /// are broken by the nearest handle point (grip frame) to the palm. An item another hand already holds comes last,
    /// so the free hand pulls the pin instead of taking the extinguisher away; a hand-to-hand pass still works when
    /// nothing else is near. A lid grip wins a tie against its own case (lift the lid, not the AED).
    /// </summary>
    public sealed class VRPartFirstFilter : IXRTargetFilter
    {
        const float Tie = 0.015f; // 1.5 cm: closer than this counts as "the same" collider distance

        static readonly List<IXRInteractable> s_Late = new List<IXRInteractable>(8);
        static readonly List<(IXRInteractable t, float d, float h, int i)> s_Keyed = new List<(IXRInteractable, float, float, int)>(16);

        public bool canProcess => true;
        public void Link(IXRInteractor interactor) { }
        public void Unlink(IXRInteractor interactor) { }

        public void Process(IXRInteractor interactor, List<IXRInteractable> targets, List<IXRInteractable> results)
        {
            results.Clear();
            s_Late.Clear();
            s_Keyed.Clear();
            Vector3 palm = Palm(interactor);
            for (int i = 0; i < targets.Count; i++)
            {
                var t = targets[i];
                if (HeldByOther(interactor, t)) { s_Late.Add(t); continue; }
                float d = t is XRBaseInteractable b ? Mathf.Sqrt(b.GetDistanceSqrToInteractor(interactor)) : 0f;
                s_Keyed.Add((t, d, (HandlePoint(t) - palm).sqrMagnitude, i));
            }
            s_Keyed.Sort((a, b) =>
            {
                if (Mathf.Abs(a.d - b.d) > Tie) return a.d.CompareTo(b.d);
                // Palm inside both a lid grip and its case: the lid grip is the deliberate, small target.
                bool la = IsLidOf(a.t, b.t), lb = IsLidOf(b.t, a.t);
                if (la != lb) return la ? -1 : 1;
                int c = a.h.CompareTo(b.h);
                return c != 0 ? c : a.i.CompareTo(b.i);
            });
            foreach (var k in s_Keyed) results.Add(k.t);
            results.AddRange(s_Late);
        }

        static bool IsLidOf(IXRInteractable part, IXRInteractable owner)
        {
            var c = part as Component;
            return c != null && c.GetComponent<VRLidHandle>() != null && owner is Component o && c.transform.IsChildOf(o.transform);
        }

        static Vector3 Palm(IXRInteractor interactor)
        {
            if (interactor is NearFarInteractor nf && nf.nearInteractionCaster is SphereInteractionCaster sc && sc.castOrigin != null)
                return sc.castOrigin.position;
            return interactor.transform.position;
        }

        static Vector3 HandlePoint(IXRInteractable x)
        {
            var pose = VRGrabPose.For(x as IXRSelectInteractable);
            if (pose != null && pose.GripFrame != null) return pose.GripFrame.position;
            if (x is XRGrabInteractable g && g.attachTransform != null) return g.attachTransform.position;
            if (x is XRBaseInteractable b && b.colliders.Count > 0 && b.colliders[0] != null) return b.colliders[0].bounds.center;
            return x.transform.position;
        }

        static bool HeldByOther(IXRInteractor me, IXRInteractable t)
        {
            if (!(t is IXRSelectInteractable s) || !s.isSelected) return false;
            foreach (var i in s.interactorsSelecting)
                if (!ReferenceEquals(i, me) && !(i is XRSocketInteractor)) return true;
            return false;
        }
    }
}
