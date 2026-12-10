using System.Text;
using Project.Core;
using Project.FS.XR;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Project.FirstAid
{
    /// <summary>
    /// VR mobile phone (the desktop P dialog as a real phone): kept in the chest belt pocket, taken in one hand and
    /// dialled with the other hand's index finger on the keypad — 1 9 8 then the green key (speaker on). Once through,
    /// keys 1-6 give the six call items (same numbering as the desktop dialog, the dispatcher asks for the next
    /// missing one), red hangs up. Every key goes through <see cref="EmergencyCall"/>: same logs, same report.
    /// </summary>
    public sealed class VRPhone : MonoBehaviour
    {
        public const float Width = 0.072f, Height = 0.15f, Depth = 0.009f;
        static readonly string[] s_Keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "*", "0", "#" };
        static readonly string[] s_ItemNames = { "Adresse exacte", "Ce qui s'est passé", "Nombre de victimes", "État des victimes", "Gestes effectués", "Numéro de rappel" };
        static readonly string[] s_Ask =
        {
            "« Quelle est l'adresse exacte ? »", "« Que se passe-t-il ? »", "« Combien de victimes ? »",
            "« Dans quel état sont-elles ? »", "« Qu'avez-vous déjà fait ? »", "« À quel numéro vous rappeler ? »",
        };

        public static VRPhone Instance { get; private set; }

        EmergencyCall _call;
        TextMeshPro _screen;
        AudioSource _speaker;
        XRGrabInteractable _grab;
        readonly StringBuilder _number = new StringBuilder(8);
        readonly StringBuilder _sb = new StringBuilder(256);
        float _sinceStored;
        Renderer[] _renderers;
        bool _shown = true;

        /// <summary>A hand this close to the pocket reveals the phone (it is not drawn in the pocket otherwise).</summary>
        public const float RevealDistance = 0.18f;
        /// <summary>In the chest pocket (belt socket).</summary>
        public bool InPocket => _grab != null && _grab.isSelected && _grab.interactorsSelecting.Count > 0 && _grab.interactorsSelecting[0] is XRSocketInteractor;
        /// <summary>Drawn: out of the pocket, or a hand reaching for it.</summary>
        public bool Shown => _shown;

        public string Number => _number.ToString();
        public XRGrabInteractable Grab => _grab;
        public VRPokeButton[] Keys { get; private set; }
        public VRPokeButton CallKey { get; private set; }
        public VRPokeButton HangKey { get; private set; }
        public string ScreenText => _screen != null ? _screen.text : "";

        public VRPokeButton Key(string k)
        {
            for (int i = 0; i < s_Keys.Length; i++) if (s_Keys[i] == k) return Keys[i];
            return null;
        }

        /// <summary>Builds the phone (VR only) and puts it in the chest pocket.</summary>
        public static VRPhone Create(EmergencyCall call)
        {
            if (Instance != null) return Instance;
            var go = new GameObject("VR_MobilePhone");
            int interactable = LayerMask.NameToLayer("Interactable");
            if (interactable >= 0) go.layer = interactable;
            var head = PlayerLocator.Head;
            go.transform.position = head != null ? head.position + head.forward * 0.3f - Vector3.up * 0.4f : Vector3.zero;

            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Body";
            body.layer = go.layer;
            body.transform.SetParent(go.transform, false);
            body.transform.localScale = new Vector3(Width, Height, Depth);
            body.GetComponent<Renderer>().sharedMaterial = RuntimeMaterials.Lit(new Color(0.08f, 0.09f, 0.1f));

            var glass = GameObject.CreatePrimitive(PrimitiveType.Quad);
            glass.name = "Screen";
            Object.DestroyImmediate(glass.GetComponent<Collider>());
            glass.layer = go.layer;
            glass.transform.SetParent(go.transform, false);
            glass.transform.localPosition = new Vector3(0f, 0.035f, Depth * 0.5f + 0.0006f);
            glass.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            glass.transform.localScale = new Vector3(Width - 0.008f, 0.07f, 1f);
            glass.GetComponent<Renderer>().sharedMaterial = RuntimeMaterials.Glow(new Color(0.03f, 0.08f, 0.12f));

            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.2f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            // Grip: phone along the fingers, screen facing out of the palm (toward the eyes), thumb on its left edge.
            var grip = new GameObject("Grip").transform;
            grip.SetParent(go.transform, false);
            grip.localPosition = new Vector3(0f, -0.02f, -Depth * 0.5f - 0.016f);
            grip.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.left);

            var grab = go.AddComponent<XRGrabInteractable>();
            grab.attachTransform = grip;
            grab.colliders.Clear();
            grab.colliders.Add(body.GetComponent<Collider>());

            var p = go.AddComponent<VRPhone>();
            p._call = call;
            p._grab = grab;
            p.Build();
            VRRigSetup.Prepare(grab);
            Instance = p;
            p.Store();
            return p;
        }

        void Build()
        {
            var face = new GameObject("Keypad").transform;
            face.SetParent(transform, false);
            face.localPosition = new Vector3(0f, -0.035f, Depth * 0.5f + 0.0015f);
            Keys = new VRPokeButton[s_Keys.Length];
            const float kw = 0.019f, kh = 0.0125f, gx = 0.022f, gy = 0.0145f;
            for (int i = 0; i < s_Keys.Length; i++)
            {
                int col = i % 3, row = i / 3;
                var b = VRPokeButton.Create(face, "Key_" + s_Keys[i], s_Keys[i], new Vector3((col - 1) * gx, 0.022f - row * gy, 0f), new Vector2(kw, kh), 0.003f, new Color(0.22f, 0.24f, 0.27f));
                b.IgnoreHolderOf = _grab;
                Label(b.transform, s_Keys[i], 0.11f);
                string k = s_Keys[i];
                b.Pressed += (_, who) => OnKey(k);
                Keys[i] = b;
            }
            CallKey = VRPokeButton.Create(face, "Key_Call", "Appeler", new Vector3(-0.017f, 0.022f - 4 * gy, 0f), new Vector2(0.028f, kh), 0.003f, new Color(0.1f, 0.65f, 0.25f));
            CallKey.IgnoreHolderOf = _grab;
            Label(CallKey.transform, "✓", 0.12f); // green ✓ / red X (☎ is not in the fonts)
            CallKey.Pressed += (_, who) => OnCall();
            HangKey = VRPokeButton.Create(face, "Key_HangUp", "Raccrocher", new Vector3(0.017f, 0.022f - 4 * gy, 0f), new Vector2(0.028f, kh), 0.003f, new Color(0.8f, 0.12f, 0.1f));
            HangKey.IgnoreHolderOf = _grab;
            Label(HangKey.transform, "X", 0.12f);
            HangKey.Pressed += (_, who) => OnHang();

            var sgo = new GameObject("ScreenText");
            sgo.layer = gameObject.layer;
            sgo.transform.SetParent(transform, false);
            sgo.transform.localPosition = new Vector3(0f, 0.035f, Depth * 0.5f + 0.0012f);
            sgo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            _screen = sgo.AddComponent<TextMeshPro>();
            _screen.rectTransform.sizeDelta = new Vector2(Width - 0.01f, 0.066f);
            _screen.fontSize = 0.07f;
            _screen.textWrappingMode = TextWrappingModes.Normal;
            _screen.alignment = TextAlignmentOptions.TopLeft;
            _screen.color = Color.white;

            _speaker = gameObject.AddComponent<AudioSource>();
            _speaker.spatialBlend = 0.6f;
            _speaker.playOnAwake = false;
            Render();
        }

        static void Label(Transform key, string text, float size)
        {
            var go = new GameObject("Label");
            go.layer = key.gameObject.layer;
            go.transform.SetParent(key, false);
            go.transform.localPosition = new Vector3(0f, 0f, 0.0022f);
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var t = go.AddComponent<TextMeshPro>();
            t.rectTransform.sizeDelta = new Vector2(0.03f, 0.015f);
            t.text = text;
            t.fontSize = size;
            t.alignment = TextAlignmentOptions.Center;
            t.color = Color.white;
        }

        /// <summary>Into a free hand (left first; the right dials): wrist menu › Secours, or the simulator's one-hand use.</summary>
        public bool TakeInHand()
        {
            foreach (var h in new[] { VRHand.Left, VRHand.Right })
            {
                if (h == null || h.GrabInteractor == null || h.GrabInteractor.hasSelection) continue;
                var gi = h.GrabInteractor;
                var mgr = gi.interactionManager;
                if (mgr == null) continue;
                if (_grab.isSelected) mgr.SelectExit(_grab.interactorsSelecting[0], (IXRSelectInteractable)_grab);
                transform.SetPositionAndRotation(h.GripAttach.position, h.GripAttach.rotation);
                mgr.SelectEnter((IXRSelectInteractor)gi, (IXRSelectInteractable)_grab);
                SetShown(true);
                return true;
            }
            return false;
        }

        bool _storePending;

        void SetShown(bool on)
        {
            if (on == _shown) return;
            _shown = on;
            if (_renderers == null) _renderers = GetComponentsInChildren<Renderer>(true);
            foreach (var r in _renderers) if (r != null) r.enabled = on;
        }

        /// <summary>Back into the chest pocket (belt socket) when there is one free.</summary>
        public void Store()
        {
            _storePending = true;
            foreach (var s in FindObjectsByType<XRSocketInteractor>())
            {
                if (!s.name.Contains("Chest") || s.hasSelection) continue;
                var at = s.attachTransform != null ? s.attachTransform : s.transform;
                transform.SetPositionAndRotation(at.position, at.rotation);
                if (s.interactionManager != null && s.CanSelect((IXRSelectInteractable)_grab)) s.interactionManager.SelectEnter((IXRSelectInteractor)s, (IXRSelectInteractable)_grab);
                return;
            }
        }

        void Tone(float pitch)
        {
            if (_speaker == null) return;
            if (_speaker.clip == null) _speaker.clip = BeepClip();
            _speaker.pitch = pitch;
            _speaker.PlayOneShot(_speaker.clip, 0.4f);
        }

        static AudioClip s_Beep;
        static AudioClip BeepClip()
        {
            if (s_Beep != null) return s_Beep;
            const int rate = 22050; int n = rate / 12;
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Sin(2f * Mathf.PI * 880f * i / rate) * (1f - (float)i / n) * 0.5f;
            s_Beep = AudioClip.Create("PhoneBeep", n, 1, rate, false);
            s_Beep.SetData(data, 0);
            return s_Beep;
        }

        void OnKey(string k)
        {
            Tone(1f + "123456789*0#".IndexOf(k) * 0.03f);
            if (_call == null) return;
            if (_call.Connected && !_call.Completed)
            {
                int item = "123456".IndexOf(k);
                if (item >= 0) _call.Give((EmergencyCall.Item)item);
            }
            else if (!_call.Connected && _number.Length < 12) _number.Append(k);
            Render();
        }

        void OnCall()
        {
            if (_call == null || _call.Connected || _number.Length == 0) return;
            Tone(0.8f);
            _call.Dial(_number.ToString());
            if (!_call.Connected) _number.Clear();
            Render();
        }

        void OnHang()
        {
            Tone(0.6f);
            if (_call != null && _call.Connected && !_call.Completed) _call.HangUp();
            else _number.Clear();
            Render();
        }

        void Render()
        {
            if (_screen == null) return;
            _sb.Clear();
            var c = _call;
            if (c == null) _sb.Append("Pas de réseau");
            else if (c.Completed) _sb.Append("<b>Appel terminé</b>\n").Append(c.ItemsGiven).Append("/6 informations\nSecours en route");
            else if (!c.Connected)
            {
                _sb.Append("<size=70%>Urgences : 198 pompiers · 190 SAMU</size>\n<b><size=150%>").Append(_number.Length > 0 ? _number.ToString() : "_").Append("</size></b>");
                if (!string.IsNullOrEmpty(c.Dialled)) _sb.Append("\n<color=#f66>").Append(c.Dialled).Append(" : mauvais service</color>");
            }
            else
            {
                _sb.Append("<size=70%>").Append(c.Dialled).Append(" · haut-parleur</size>\n");
                int next = -1;
                for (int i = 0; i < 6; i++) if (!c.Has((EmergencyCall.Item)i)) { next = i; break; }
                if (next >= 0) _sb.Append("<color=#9cf>").Append(s_Ask[next]).Append("</color>\n");
                _sb.Append("<size=62%>");
                for (int i = 0; i < 6; i++)
                    _sb.Append(c.Has((EmergencyCall.Item)i) ? "<color=#5f5>✓</color>" : " ").Append(i + 1).Append(' ').Append(s_ItemNames[i]).Append('\n');
                _sb.Append("</size>");
            }
            _screen.text = _sb.ToString();
        }

        void OnEnable() { if (EmergencyCall.Instance != null) EmergencyCall.Instance.Changed += Render; }
        void OnDisable() { if (EmergencyCall.Instance != null) EmergencyCall.Instance.Changed -= Render; }
        void OnDestroy() { if (Instance == this) Instance = null; }

        void Update()
        {
            if (_call == null) { _call = EmergencyCall.Instance; if (_call != null) { _call.Changed -= Render; _call.Changed += Render; Render(); } }
            // In the pocket the phone is not drawn (seen from the eyes it was a black bar on the chest) until a hand
            // reaches for it.
            bool reach = false;
            if (InPocket)
                foreach (var h in VRHand.Both)
                    if (h != null && (h.PalmPosition - transform.position).sqrMagnitude < RevealDistance * RevealDistance) reach = true;
            SetShown(!InPocket || reach);
            // Dropped and left lying around for 20 s (or fallen far): back into the pocket.
            // The chest socket cannot take the phone on its spawn frame (not registered yet): keep trying, holding it
            // there, instead of letting it fall to the floor.
            if (_grab.isSelected) { _sinceStored = 0f; if (InPocket || _grab.interactorsSelecting.Count > 0) _storePending = false; return; }
            if (_storePending) { Store(); return; }
            _sinceStored += Time.deltaTime;
            var head = PlayerLocator.Head;
            if (_sinceStored > 20f || (head != null && (transform.position - head.position).sqrMagnitude > 25f)) { _sinceStored = 0f; Store(); }
        }
    }
}
