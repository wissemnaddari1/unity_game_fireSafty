using Project.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Project.FS.XR
{
    /// <summary>
    /// UI input per platform. VR: the EventSystem runs the XR UI Input Module (hand ray: hover highlight, trigger =
    /// click; index poke), and canvases made for the hands carry a Tracked Device Graphic Raycaster with the head
    /// camera as event camera. Desktop: the Input System UI module (mouse) as before.
    /// </summary>
    public static class VRUIInput
    {
        public static EventSystem Ensure()
        {
            var es = EventSystem.current != null ? EventSystem.current : Object.FindAnyObjectByType<EventSystem>();
            if (es != null) return es;
            var go = new GameObject("EventSystem", typeof(EventSystem));
            go.AddComponent<InputSystemUIInputModule>();
            return go.GetComponent<EventSystem>();
        }

        public static void Apply(bool vr)
        {
            var es = Ensure();
            var xr = es.GetComponent<XRUIInputModule>();
            var mouse = es.GetComponent<InputSystemUIInputModule>();
            if (vr)
            {
                if (xr == null) xr = es.gameObject.AddComponent<XRUIInputModule>();
                xr.enableXRInput = true;
                xr.enabled = true;
                if (mouse != null) mouse.enabled = false;
            }
            else
            {
                if (xr != null) xr.enabled = false;
                if (mouse == null) mouse = es.gameObject.AddComponent<InputSystemUIInputModule>();
                mouse.enabled = true;
            }
        }

        /// <summary>World-space canvas the hands use: event camera = the head, tracked-device raycaster (rays, poke).</summary>
        public static void MakeHandCanvas(Canvas canvas)
        {
            canvas.renderMode = RenderMode.WorldSpace;
            var head = PlayerLocator.Head;
            canvas.worldCamera = head != null ? head.GetComponent<Camera>() : Camera.main;
            if (canvas.GetComponent<TrackedDeviceGraphicRaycaster>() == null) canvas.gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();
        }

        public static bool IsXRModuleActive()
        {
            var es = EventSystem.current != null ? EventSystem.current : Object.FindAnyObjectByType<EventSystem>();
            var xr = es != null ? es.GetComponent<XRUIInputModule>() : null;
            return xr != null && xr.isActiveAndEnabled;
        }
    }
}
