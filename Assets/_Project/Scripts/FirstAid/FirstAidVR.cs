using Project.FS.XR;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Project.FirstAid
{
    /// <summary>
    /// VR first aid set-up, run when the VR rig prepares the level (Desktop never runs it): the first-aid kit's
    /// contents become real items for the hands — compresses, burn gel, survival blanket, plus a bandage roll,
    /// scissors and a CPR face shield — each one laid on a victim does the matching first-aid action.
    /// </summary>
    public static class FirstAidVR
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void Hook()
        {
            VRRigSetup.LevelPrepared -= Prepare;
            VRRigSetup.LevelPrepared += Prepare;
        }

        public static void Prepare()
        {
            foreach (var kit in Object.FindObjectsByType<EquipmentCase>(FindObjectsInactive.Include)) PrepareKit(kit);
            foreach (var v in Object.FindObjectsByType<Victim>(FindObjectsInactive.Include))
                if (v.GetComponent<VictimVRGestures>() == null) v.gameObject.AddComponent<VictimVRGestures>();
            foreach (var a in Object.FindObjectsByType<AedUnit>(FindObjectsInactive.Include))
                if (a.GetComponent<VRAedHands>() == null) a.gameObject.AddComponent<VRAedHands>();
            var call = EmergencyCall.Instance != null ? EmergencyCall.Instance : Object.FindAnyObjectByType<EmergencyCall>(FindObjectsInactive.Include);
            if (call != null) VRPhone.Create(call);
        }

        /// <summary>Kit parts that become items, and the VR-only items added to the kit.</summary>
        static readonly (string name, Vector3 local, Vector3 size, Color color, PrimitiveType shape)[] s_Extra =
        {
            ("Bandage", new Vector3(-0.09f, 0.02f, 0.07f), new Vector3(0.05f, 0.025f, 0.05f), new Color(0.96f, 0.96f, 0.93f), PrimitiveType.Cylinder),
            ("Scissors", new Vector3(0.0f, 0.015f, 0.08f), new Vector3(0.11f, 0.01f, 0.035f), new Color(0.75f, 0.1f, 0.12f), PrimitiveType.Cube),
            ("CPRFaceShield", new Vector3(0.1f, 0.02f, 0.07f), new Vector3(0.07f, 0.02f, 0.06f), new Color(0.2f, 0.55f, 0.85f), PrimitiveType.Cube),
        };

        public static void PrepareKit(EquipmentCase kit)
        {
            var contents = kit != null ? kit.Contents : null;
            if (contents == null || contents.transform.Find("Bandage") != null) return; // already prepared
            foreach (var e in s_Extra)
            {
                var go = GameObject.CreatePrimitive(e.shape);
                go.name = e.name;
                go.transform.SetParent(contents.transform, false);
                go.transform.localPosition = e.local;
                go.transform.localScale = e.shape == PrimitiveType.Cylinder ? new Vector3(e.size.x, e.size.y * 0.5f, e.size.z) : e.size;
                go.GetComponent<Renderer>().sharedMaterial = RuntimeMaterials.Lit(e.color);
            }
            var kitCols = kit.GetComponentsInChildren<Collider>(true);
            foreach (Transform part in contents.transform)
                if (part.GetComponent<XRGrabInteractable>() == null && part.GetComponent<Project.FS.XR.InteractableBehaviour>() == null)
                    MakeItem(part.gameObject, kitCols); // gloves etc. are items already
        }

        static void MakeItem(GameObject go, Collider[] kitCols)
        {
            int layer = LayerMask.NameToLayer("Interactable");
            if (layer >= 0) go.layer = layer;
            var col = go.GetComponent<Collider>();
            if (col == null) col = go.AddComponent<BoxCollider>();
            foreach (var k in kitCols) if (k != null && k != col) Physics.IgnoreCollision(col, k, true);
            var rb = go.GetComponent<Rigidbody>();
            if (rb == null) rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.1f;
            rb.constraints = RigidbodyConstraints.FreezeAll; // stays in the open kit until taken
            go.AddComponent<VRPoseKind>().kind = "SmallItem";
            var grab = go.AddComponent<XRGrabInteractable>();
            grab.colliders.Clear();
            grab.colliders.Add(col);
            VRRigSetup.Prepare(grab);
            grab.retainTransformParent = false;
            grab.selectEntered.AddListener(_ =>
            {
                rb.constraints = RigidbodyConstraints.None;
                if (go.transform.parent != null) go.transform.SetParent(null, true);
            });
        }
    }
}
