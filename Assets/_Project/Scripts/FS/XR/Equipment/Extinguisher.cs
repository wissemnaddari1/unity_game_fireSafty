using Project.Core;
using Project.Fire;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// Portable extinguisher (water / foam / CO2 / powder) and hose reel (unlimited, tethered).
    /// PASS: the pin must be pulled (VR: grab the ring with the other hand; desktop: Q or E on the ring),
    /// aim at the base of the flames, squeeze the lever (trigger / left mouse), sweep side to side.
    /// The jet queries the fire simulation (NonAlloc) at 10 Hz and applies the agent with an aim quality
    /// computed from where the jet crosses the flame column. Wrong agent → flare-up / shock hazard,
    /// logged and scored. Charge, pressure gauge, lever, hose and haptics are all driven here.
    /// VR: one hand holds the body by the handle (grip); the second hand can take the hose / nozzle (third grab
    /// point: the pin ring); trigger on the holding hand squeezes the lever; held in one hand, the nozzle points where
    /// that controller points (real sweep). A gauge label shows pressure and charge while held; the aim line (where the
    /// jet goes) shows in Guided mode.
    /// </summary>
    public sealed class Extinguisher : InteractableBehaviour, ISecondaryAction
    {
        const float TickInterval = 0.1f;

        [Header("Parts")]
        [SerializeField] ExtinguisherPin pin;
        [SerializeField] GameObject tamperSeal;
        [SerializeField] Transform lever;
        [SerializeField] float leverSqueezeAngle = -16f;
        [SerializeField] Transform nozzlePivot;
        [SerializeField] Transform nozzle;
        [Tooltip("Where the nozzle is held while discharging (in front of the body); rest pose = nozzlePivot's initial pose.")]
        [SerializeField] Transform aimPose;
        [SerializeField] Transform gaugeNeedle;
        [SerializeField] float needleEmptyDeg = 70f;
        [SerializeField] float needleFullDeg = -55f;
        [Header("Hose")]
        [SerializeField] LineRenderer hose;
        [SerializeField] Transform hoseRoot;
        [SerializeField] Transform tetherAnchor;
        [SerializeField] float tetherLength = 18f;
        [Header("FX")]
        [SerializeField] ParticleSystem jet;
        [SerializeField] ParticleSystem impact;
        [SerializeField] AudioSource dischargeAudio;
        [SerializeField] AudioSource oneShotAudio;
        [SerializeField] AudioClip pinClip;
        [SerializeField] AudioClip emptyClip;
        [Header("VR")]
        [Tooltip("Second-hand grip on the hose / nozzle (VR). Optional.")]
        [SerializeField] ExtinguisherHose hoseGrip;

        readonly int[] _nodes = new int[24];
        readonly Vector3[] _hosePts = new Vector3[14];
        readonly PassTracker _pass = new PassTracker();
        float _charge;
        float _tickAcc;
        float _leverT;
        float _hapticAcc;
        float _lastWrongLog = -10f;
        bool _wasDischarging;
        bool _loggedEmpty;
        bool _hadTarget;
        float _targetDistance = -1f, _targetAimH, _targetLateral;
        Quaternion _nozzleRest;
        Vector3 _nozzleRestPos;
        LineRenderer _aimLine;
        TMPro.TextMeshPro _gaugeLabel;
        Transform _gaugeFace;
        float _gaugeLabelT;
        int _gaugeKey = -1;
        readonly Vector3[] _aimPts = new Vector3[12];
        public const float HoseLength = 0.62f;

        public PassTracker Pass => _pass;
        public bool PinPulled => pin == null || pin.Pulled;
        public float Charge01 => Definition == null || Definition.unlimited ? 1f : Mathf.Clamp01(_charge / Mathf.Max(0.01f, Definition.charge));
        public float Pressure01 => Definition != null && Definition.unlimited ? 1f : Mathf.Sqrt(Charge01);
        public bool IsDischarging { get; private set; }
        /// <summary>Jet particles / discharge sound running (read only: debug overlay, tests).</summary>
        public bool JetVfxPlaying => jet != null && jet.isPlaying && jet.emission.enabled;
        public bool JetAudioPlaying => dischargeAudio != null && dischargeAudio.isPlaying;
        public ExtinguishingAgent Agent => Definition != null ? Definition.agent : ExtinguishingAgent.Water;
        public bool HasTarget => _hadTarget;
        /// <summary>Fire class of the node the jet hits (debug overlay), "-" when none.</summary>
        public string TargetFireClass { get; private set; } = "-";
        /// <summary>The lever is squeezed (trigger / mouse), whether or not anything comes out.</summary>
        public bool LeverPressed => IsUsing;
        /// <summary>Lever travel 0..1 (0.12 = blocked by the pin).</summary>
        public float LeverTravel => _leverT;
        public Transform Lever => lever;
        public LineRenderer AimLine => _aimLine;
        public TMPro.TextMeshPro GaugeLabel => _gaugeLabel;
        public float TargetAimHeight01 => _targetAimH;
        public float TargetDistance => _targetDistance;
        public Transform Nozzle => nozzle;
        public Transform NozzlePivot => nozzlePivot;
        public ExtinguisherHose HoseGrip => hoseGrip;
        public ExtinguisherPin PinPart => pin;
        public string SecondaryLabel => PinPulled ? null : "Pull pin";

        /// <summary>Raised when a PASS attempt ends (release / empty): (extinguisher, score 0-100, flags).</summary>
        public static event System.Action<Extinguisher, int, PassFlags> PassCompleted;

        protected override void Awake()
        {
            base.Awake();
            _charge = Definition != null ? Definition.charge : 6f;
            if (Definition != null)
            {
                _pass.MinSafeDistance = Definition.minSafeDistance;
                _pass.MaxEffectiveDistance = Definition.range;
            }
            if (nozzlePivot != null) { _nozzleRest = nozzlePivot.localRotation; _nozzleRestPos = nozzlePivot.localPosition; }
            if (pin != null) pin.Bind(this);
            if (jet != null) { var em = jet.emission; em.enabled = false; }
            _gaugeFace = transform.Find("GaugeFace");
            UpdateGauge();
        }

        public void Secondary(IInteractor interactor) => PullPin(interactor);

        /// <summary>Runtime wiring of the VR hose grip (added by the VR setup when the prefab has none).</summary>
        public void SetHoseGrip(ExtinguisherHose h) => hoseGrip = h;

        public void PullPin(IInteractor interactor)
        {
            if (PinPulled && pin != null && pin.Pulled) return;
            if (pin != null) pin.Detach();
            if (tamperSeal != null) tamperSeal.SetActive(false);
            _pass.PullPin();
            if (oneShotAudio != null && pinClip != null) oneShotAudio.PlayOneShot(pinClip);
            interactor?.SendHaptic(0.45f, 0.05f);
            DecisionLog.Shared.Add(EquipCodes.PinPulled, DisplayName, DecisionSeverity.Good, interactor != null ? InteractionNames.Of(interactor.Kind) : "auto");
            EquipmentEvents.Raise(EquipCodes.PinPulled, DisplayName, transform.position);
        }

        protected override void OnGrabbed(IInteractor interactor)
        {
            _pass.Reset();
            if (PinPulled && pin != null && pin.Pulled) _pass.PullPin();
        }

        protected override void OnUseStarted(IInteractor interactor)
        {
            if (!PinPulled)
            {
                _pass.SqueezeBlocked();
                interactor.SendHaptic(0.9f, 0.04f);
                DecisionLog.Shared.Add(EquipCodes.SqueezePinIn, DisplayName, DecisionSeverity.Warning, InteractionNames.Of(interactor.Kind));
                EquipmentEvents.Raise(EquipCodes.SqueezePinIn, DisplayName, transform.position);
            }
        }

        protected override void OnReleased(IInteractor interactor)
        {
            ReportPass();
        }

        void ReportPass()
        {
            if (_pass.DischargeTime < 0.5f) return;
            int score = _pass.Score;
            var flags = _pass.Flags;
            DecisionLog.Shared.Add(EquipCodes.PassResult, DisplayName + " PASS " + score + " (" + flags + ")",
                score >= 80 ? DecisionSeverity.Good : score >= 40 ? DecisionSeverity.Warning : DecisionSeverity.Error, "PASS");
            EquipmentEvents.Raise(EquipCodes.PassResult, DisplayName, transform.position);
            PassCompleted?.Invoke(this, score, flags);
            _pass.Reset();
            if (PinPulled) _pass.PullPin();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            bool hasAgent = Definition == null || Definition.unlimited || _charge > 0f;
            bool discharging = IsHeld && IsUsing && PinPulled && hasAgent;
            IsDischarging = discharging;

            AimNozzle(dt);

            float leverTarget = IsUsing && PinPulled ? 1f : (IsUsing ? 0.12f : 0f);
            _leverT = Mathf.MoveTowards(_leverT, leverTarget, dt * 10f);
            if (lever != null) lever.localRotation = Quaternion.Euler(leverSqueezeAngle * _leverT, 0f, 0f);

            if (discharging != _wasDischarging)
            {
                _wasDischarging = discharging;
                if (jet != null) { var em = jet.emission; em.enabled = discharging; }
                if (dischargeAudio != null) { if (discharging) dischargeAudio.Play(); else dischargeAudio.Stop(); }
                if (discharging)
                {
                    DecisionLog.Shared.Add(EquipCodes.Discharge, DisplayName, DecisionSeverity.Info, "PASS");
                    EquipmentEvents.Raise(EquipCodes.Discharge, DisplayName, transform.position);
                }
            }

            if (discharging)
            {
                float p = Pressure01;
                if (jet != null)
                {
                    var main = jet.main;
                    main.startSpeedMultiplier = Mathf.Lerp(2f, Definition != null ? Definition.range * 2.2f : 8f, p);
                }
                if (dischargeAudio != null) dischargeAudio.pitch = Mathf.Lerp(0.7f, 1.05f, p);
                _hapticAcc += dt;
                if (_hapticAcc >= 0.1f)
                {
                    _hapticAcc = 0f;
                    Holder?.SendHaptic(0.12f + 0.18f * p, 0.1f);
                    // Recoil in the hand on the hose (VR): the jet pushes back on the nozzle.
                    if (hoseGrip != null && hoseGrip.Holder != null) hoseGrip.Holder.SendHaptic(0.2f + 0.3f * p, 0.1f);
                }
                _tickAcc += dt;
                while (_tickAcc >= TickInterval)
                {
                    _tickAcc -= TickInterval;
                    ApplyTick(TickInterval);
                }
            }
            else
            {
                _tickAcc = 0f;
                _hadTarget = false;
            }

            _pass.Sample(dt, discharging, _hadTarget, _targetDistance, _targetAimH, _targetLateral);

            if (IsHeld && IsUsing && PinPulled && !hasAgent && !_loggedEmpty)
            {
                _loggedEmpty = true;
                if (oneShotAudio != null && emptyClip != null) oneShotAudio.PlayOneShot(emptyClip);
                DecisionLog.Shared.Add(EquipCodes.Empty, DisplayName, DecisionSeverity.Warning, "PASS");
                EquipmentEvents.Raise(EquipCodes.Empty, DisplayName, transform.position);
                ReportPass();
            }
            UpdateGauge();
        }

        void LateUpdate()
        {
            UpdateHose();
            UpdateAimLine();
            UpdateGaugeLabel();
            if (tetherAnchor != null && IsHeld)
            {
                // Hose reel: the nozzle cannot be carried further than the hose length.
                Vector3 d = transform.position - tetherAnchor.position;
                if (d.sqrMagnitude > tetherLength * tetherLength)
                    transform.position = tetherAnchor.position + d.normalized * tetherLength;
            }
        }

        void AimNozzle(float dt)
        {
            if (nozzlePivot == null) return;
            float k = 1f - Mathf.Exp(-10f * dt);
            Vector3 wantPos = IsHeld && aimPose != null ? aimPose.localPosition : _nozzleRestPos;
            if (hoseGrip == null || !hoseGrip.HeldByHand) nozzlePivot.localPosition = Vector3.Lerp(nozzlePivot.localPosition, wantPos, k);
            var di = DesktopInteractor.Active;
            if (IsHeld && di != null && ReferenceEquals(Holder, di))
            {
                // Desktop (first/third person): the hose follows the camera aim point.
                Vector3 dir = LobTo(di.AimPoint()) - nozzlePivot.position;
                if (dir.sqrMagnitude > 0.01f)
                {
                    Quaternion want = Quaternion.LookRotation(dir, Vector3.up);
                    nozzlePivot.rotation = Quaternion.Slerp(nozzlePivot.rotation, want, 1f - Mathf.Exp(-18f * dt));
                }
            }
            else if (hoseGrip != null && hoseGrip.TryGetNozzlePose(nozzlePivot, out Vector3 hp, out Quaternion hr))
            {
                // VR, second hand on the hose: the nozzle is where that hand is, aimed where it points.
                float kh = 1f - Mathf.Exp(-30f * dt);
                nozzlePivot.SetPositionAndRotation(Vector3.Lerp(nozzlePivot.position, hp, kh), Quaternion.Slerp(nozzlePivot.rotation, hr, kh));
            }
            else if (AimsWhereThePlayerLooks(out Vector3 look))
            {
                Vector3 dir = LobTo(look) - nozzlePivot.position;
                if (dir.sqrMagnitude > 0.01f)
                    nozzlePivot.rotation = Quaternion.Slerp(nozzlePivot.rotation, Quaternion.LookRotation(dir, Vector3.up), 1f - Mathf.Exp(-18f * dt));
            }
            else if (IsHeld && Holder != null && Holder.Kind == InteractorKind.XRController && Holder.AttachPoint != null)
            {
                // VR, one hand: the nozzle points where the holding controller points (aim and sweep with the real
                // hand; the simulator's one-hand mode uses the same rule).
                Vector3 f = Holder.AttachPoint.forward;
                Quaternion want = Quaternion.LookRotation(f, Mathf.Abs(f.y) > 0.95f ? Holder.AttachPoint.up : Vector3.up);
                nozzlePivot.rotation = Quaternion.Slerp(nozzlePivot.rotation, want, 1f - Mathf.Exp(-18f * dt));
            }
            else
            {
                // Resting (or another holder): the nozzle follows the aim pose (held) or hangs in its holder.
                Quaternion want = IsHeld && aimPose != null ? aimPose.localRotation : _nozzleRest;
                nozzlePivot.localRotation = Quaternion.Slerp(nozzlePivot.localRotation, want, k);
            }
        }

        /// <summary>Fall of the jet after <paramref name="t"/> metres (water and foam drop, gas and powder much less).</summary>
        float Drop(float t) => (Agent == ExtinguishingAgent.Water || Agent == ExtinguishingAgent.Foam ? 0.045f : 0.015f) * t * t;

        /// <summary>Where to point so that the falling jet lands on <paramref name="p"/>: what the player looks at is what gets wet.</summary>
        Vector3 LobTo(Vector3 p) => p + Vector3.up * Drop(Mathf.Min(Vector3.Distance(p, nozzlePivot.position), Definition != null ? Definition.range : 4f));

        static readonly RaycastHit[] s_Look = new RaycastHit[12];

        /// <summary>
        /// Simulator, holding hand not selected: the mouse turns the head, not the hand, so the nozzle follows the look
        /// (the resting hand pointed over the fire and nothing the player did could lower it). With the hand selected
        /// (T / Y) the nozzle follows the hand, as in a headset.
        /// </summary>
        bool AimsWhereThePlayerLooks(out Vector3 point)
        {
            point = default;
            var sim = VRSimulatorHands.Instance;
            var head = PlayerLocator.Head;
            if (!IsHeld || sim == null || head == null || Holder == null || Holder.Kind != InteractorKind.XRController || sim.IsSelected(Holder.Hand)) return false;
            int n = Physics.RaycastNonAlloc(head.position, head.forward, s_Look, 12f, ~LayerMask.GetMask("Player", "UI"), QueryTriggerInteraction.Ignore);
            float best = 12f;
            for (int i = 0; i < n; i++)
            {
                var c = s_Look[i].collider;
                if (s_Look[i].distance >= best || c.transform.IsChildOf(transform) || c.GetComponentInParent<VRHand>() != null) continue;
                best = s_Look[i].distance;
            }
            point = head.position + head.forward * best;
            return true;
        }

        void ApplyTick(float dt)
        {
            var def = Definition;
            float rate = def != null ? def.charge / Mathf.Max(1f, def.dischargeSeconds) : 0.2f;
            float p = Pressure01;
            float used = rate * dt * Mathf.Lerp(0.4f, 1f, p);
            if (def == null || !def.unlimited) _charge = Mathf.Max(0f, _charge - used);

            _hadTarget = false;
            _targetDistance = -1f;
            TargetFireClass = "-";
            var fs = FireSystem.Instance;
            if (fs == null || nozzle == null) return;
            float range = (def != null ? def.range : 4f) * Mathf.Lerp(0.45f, 1f, p);
            Vector3 origin = nozzle.position;
            Vector3 dir = nozzle.forward;
            int n = fs.BurningNodesInCone(origin, dir, range + 0.5f, 30f, _nodes);
            if (n == 0) return;

            int hits = 0;
            float bestD = float.MaxValue;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < n; i++)
                {
                    int node = _nodes[i];
                    if (!JetCrosses(fs, node, origin, dir, out float d, out float aimH, out Vector3 cross)) continue;
                    if (pass == 0)
                    {
                        hits++;
                        if (d < bestD)
                        {
                            bestD = d;
                            TargetFireClass = fs.ClassOf(node).ToString();
                            _targetAimH = aimH;
                            Vector3 flatTo = fs.Sim.Position(node) - origin; flatTo.y = 0f;
                            Vector3 flatDir = dir; flatDir.y = 0f;
                            _targetLateral = Vector3.SignedAngle(flatTo, flatDir, Vector3.up);
                        }
                        continue;
                    }
                    float quality = aimH <= 0.35f ? 1f : Mathf.Lerp(1f, 0.25f, (aimH - 0.35f) / 0.65f);
                    var outcome = fs.ApplyAgent(node, Agent, used / hits, quality);
                    if (impact != null)
                    {
                        impact.transform.position = cross;
                        impact.Emit(2);
                    }
                    if (outcome == AgentOutcome.FlareUp || outcome == AgentOutcome.ElectricalHazard || outcome == AgentOutcome.GasHazard)
                        WrongAgent(fs, node, outcome);
                }
                if (hits == 0) return;
            }
            _hadTarget = true;
            _targetDistance = bestD;
        }

        bool JetCrosses(FireSystem fs, int node, Vector3 origin, Vector3 dir, out float distance, out float aimH01, out Vector3 cross)
        {
            Vector3 pos = fs.Sim.Position(node);
            Vector3 to = pos - origin;
            float t = Vector3.Dot(to, dir);
            distance = new Vector2(to.x, to.z).magnitude;
            aimH01 = 1f;
            cross = pos;
            if (t <= 0.1f) return false;
            cross = origin + dir * t;
            cross.y -= Drop(t);
            var fo = fs.OwnerOf(node);
            float radius = fo != null && fo.fuelType != null ? fo.fuelType.flameRadius : 0.3f;
            float flameH = Mathf.Max(0.2f, fs.FlameHeight(node));
            float lateral = new Vector2(cross.x - pos.x, cross.z - pos.z).magnitude;
            float spread = 0.15f + t * Mathf.Tan((Definition != null ? Definition.coneHalfAngle : 9f) * Mathf.Deg2Rad);
            if (lateral > radius + spread) return false;
            float h = cross.y - pos.y;
            if (h < -0.35f || h > flameH + 0.25f) return false;
            aimH01 = Mathf.Clamp01(h / flameH);
            return true;
        }

        void WrongAgent(FireSystem fs, int node, AgentOutcome outcome)
        {
            Holder?.SendHaptic(1f, 0.25f);
            if (Time.time - _lastWrongLog < 3f) return;
            _lastWrongLog = Time.time;
            string detail = DisplayName + " on class " + fs.ClassOf(node) + " → " + outcome;
            DecisionLog.Shared.Add(EquipCodes.WrongAgent, detail, outcome == AgentOutcome.FlareUp ? DecisionSeverity.Error : DecisionSeverity.Critical, "PASS");
            EquipmentEvents.Raise(EquipCodes.WrongAgent, DisplayName, nozzle.position);
        }

        void UpdateGauge()
        {
            if (gaugeNeedle == null) return;
            gaugeNeedle.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(needleEmptyDeg, needleFullDeg, Pressure01));
        }

        public void UpdateHose()
        {
            if (hose == null || hoseRoot == null || nozzlePivot == null) return;
            // Positions are in the LineRenderer's local space (useWorldSpace = false) so the hose also
            // looks right in edit mode and on prefabs placed anywhere.
            Transform lr = hose.transform;
            // A soft hose: cubic Bezier leaving the valve along the outlet and entering the nozzle along its axis,
            // with the slack of a ~62 cm hose hanging below (never a straight stiff rod).
            Vector3 wa = hoseRoot.position, wb = nozzlePivot.position;
            float d = Vector3.Distance(wa, wb);
            float L = tetherAnchor != null ? Mathf.Max(d * 1.08f, d + 0.3f) : Mathf.Max(HoseLength, d * 1.05f);
            float slack = Mathf.Sqrt(Mathf.Max(0f, L * L - d * d)) * 0.5f;
            float handle = Mathf.Clamp(d * 0.35f, 0.05f, 0.25f);
            Vector3 w1 = wa + hoseRoot.forward * handle + Vector3.down * slack * 0.6f;
            Vector3 w2 = wb - nozzlePivot.forward * handle + Vector3.down * slack * 0.9f;
            Vector3 a = lr.InverseTransformPoint(wa), c1 = lr.InverseTransformPoint(w1), c2 = lr.InverseTransformPoint(w2), b = lr.InverseTransformPoint(wb);
            int count = _hosePts.Length;
            for (int i = 0; i < count; i++)
            {
                float t = i / (count - 1f), u = 1f - t;
                _hosePts[i] = u * u * u * a + 3f * u * u * t * c1 + 3f * u * t * t * c2 + t * t * t * b;
            }
            if (hose.positionCount != count) hose.positionCount = count;
            hose.SetPositions(_hosePts);
        }

        /// <summary>Guided mode, VR, held: a thin line along the jet's path (nozzle forward, with the agent's drop).</summary>
        void UpdateAimLine()
        {
            bool on = IsHeld && nozzle != null && PlayerLocator.IsVR && GameSession.Mode == TrainingMode.Guided;
            if (!on) { if (_aimLine != null && _aimLine.enabled) _aimLine.enabled = false; return; }
            if (_aimLine == null)
            {
                var go = new GameObject("AimLine");
                go.transform.SetParent(transform, false);
                _aimLine = go.AddComponent<LineRenderer>();
                _aimLine.useWorldSpace = true;
                _aimLine.widthMultiplier = 0.006f;
                _aimLine.numCapVertices = 2;
                _aimLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _aimLine.receiveShadows = false;
                _aimLine.sharedMaterial = RuntimeMaterials.Glow(new Color(0.2f, 0.9f, 1f));
                _aimLine.positionCount = _aimPts.Length;
            }
            _aimLine.enabled = true;
            float range = (Definition != null ? Definition.range : 4f) * Mathf.Lerp(0.45f, 1f, Pressure01);
            float drop = Agent == ExtinguishingAgent.Water || Agent == ExtinguishingAgent.Foam ? 0.045f : 0.015f;
            Vector3 o = nozzle.position, f = nozzle.forward;
            for (int i = 0; i < _aimPts.Length; i++)
            {
                float t = range * i / (_aimPts.Length - 1f);
                _aimPts[i] = o + f * t + Vector3.down * drop * t * t;
            }
            _aimLine.SetPositions(_aimPts);
        }

        /// <summary>VR, held: pressure and charge in words above the gauge, turned to the eyes (refreshed at 5 Hz).</summary>
        void UpdateGaugeLabel()
        {
            bool on = IsHeld && PlayerLocator.IsVR && PlayerLocator.Head != null;
            if (!on) { if (_gaugeLabel != null && _gaugeLabel.gameObject.activeSelf) _gaugeLabel.gameObject.SetActive(false); return; }
            if (_gaugeLabel == null)
            {
                var go = new GameObject("GaugeLabel");
                go.transform.SetParent(transform, false);
                _gaugeLabel = go.AddComponent<TMPro.TextMeshPro>();
                _gaugeLabel.rectTransform.sizeDelta = new Vector2(0.2f, 0.06f);
                _gaugeLabel.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
                _gaugeLabel.fontSize = 0.12f;
                _gaugeLabel.alignment = TMPro.TextAlignmentOptions.Center;
                _gaugeLabel.color = Color.white;
                _gaugeLabel.outlineWidth = 0.25f;
                _gaugeLabel.outlineColor = new Color32(0, 0, 0, 255);
            }
            if (!_gaugeLabel.gameObject.activeSelf) _gaugeLabel.gameObject.SetActive(true);
            Vector3 anchor = _gaugeFace != null ? _gaugeFace.position : transform.position + transform.up * 0.5f;
            var head = PlayerLocator.Head;
            Vector3 p = anchor + Vector3.up * 0.07f + (head.position - anchor).normalized * 0.03f;
            _gaugeLabel.transform.SetPositionAndRotation(p, Quaternion.LookRotation(p - head.position, Vector3.up));
            if ((_gaugeLabelT -= Time.deltaTime) > 0f) return;
            _gaugeLabelT = 0.2f;
            int pr = Mathf.RoundToInt(Pressure01 * 100f), ch = Mathf.RoundToInt(Charge01 * 100f);
            int key = pr * 1000 + ch * 2 + (PinPulled ? 1 : 0);
            if (key == _gaugeKey) return; // text only rebuilt when a value changes (no garbage while steady)
            _gaugeKey = key;
            string col = pr > 50 ? "#5EE07A" : pr > 20 ? "#FFC23D" : "#FF5A4A";
            _gaugeLabel.text = "<color=" + col + ">Pression " + pr + " %</color>\nCharge " + ch + " %" + (PinPulled ? "\n<color=#7CE38B>Goupille retirée</color>" : "\n<color=#FFC23D>Goupille en place</color>");
        }

        /// <summary>Refill (training reset between scenarios).</summary>
        public void Refill()
        {
            _charge = Definition != null ? Definition.charge : 6f;
            _loggedEmpty = false;
            if (pin != null) pin.Reattach();
            if (tamperSeal != null) tamperSeal.SetActive(true);
            _pass.Reset();
        }
    }
}
