using Project.Core;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// Procedural locomotion for the placeholder avatar (used until the Humanoid/Mixamo Animator
    /// of phase B5 replaces it): idle breathing + weight shift, walk/run stride, crouch-walk,
    /// crawl, turn-in-place steps, and a "holding" arm pose. Pure transform math, no allocations.
    /// </summary>
    public sealed class ProceduralAvatarAnimator : MonoBehaviour
    {
        [SerializeField] DesktopPlayerController controller;
        [SerializeField] AvatarFacing facing;
        [SerializeField] DesktopInteractor interactor;
        [SerializeField] Transform hips, spine, head;
        [SerializeField] Transform leftShoulder, rightShoulder, leftElbow, rightElbow;
        [SerializeField] Transform leftHip, rightHip, leftKnee, rightKnee;
        [SerializeField] float hipsStandHeight = 0.95f;
        [SerializeField] float strideCyclesPerMetre = 0.75f;

        Quaternion _rHips, _rSpine, _rHead, _rLS, _rRS, _rLE, _rRE, _rLH, _rRH, _rLK, _rRK;
        float _phase, _time, _crouch, _crawl, _hold;

        void Awake()
        {
            _rHips = Rest(hips); _rSpine = Rest(spine); _rHead = Rest(head);
            _rLS = Rest(leftShoulder); _rRS = Rest(rightShoulder); _rLE = Rest(leftElbow); _rRE = Rest(rightElbow);
            _rLH = Rest(leftHip); _rRH = Rest(rightHip); _rLK = Rest(leftKnee); _rRK = Rest(rightKnee);
        }

        static Quaternion Rest(Transform t) => t != null ? t.localRotation : Quaternion.identity;

        void LateUpdate()
        {
            if (controller == null || hips == null) return;
            float dt = Time.deltaTime;
            _time += dt;
            float speed = controller.PlanarSpeed;
            Stance st = controller.Stance;
            float k = 1f - Mathf.Exp(-8f * dt);
            _crouch = Mathf.Lerp(_crouch, st == Stance.Crouch ? 1f : 0f, k);
            _crawl = Mathf.Lerp(_crawl, st == Stance.Crawl ? 1f : 0f, k);
            _hold = Mathf.Lerp(_hold, interactor != null && interactor.Held != null ? 1f : 0f, k);

            float turn = facing != null && facing.IsTurningInPlace ? Mathf.Abs(facing.TurnSignal) : 0f;
            float stepRate = speed * strideCyclesPerMetre + turn * 1.2f;
            _phase += stepRate * dt * Mathf.PI * 2f;
            float s = Mathf.Sin(_phase);
            float c = Mathf.Cos(_phase);
            float move01 = Mathf.Clamp01(speed / 1.6f + turn * 0.5f);
            float run = Mathf.Clamp01((speed - 1.8f) / 2.2f);

            // Breathing + idle weight shift so the avatar is never frozen.
            float breath = Mathf.Sin(_time * 1.6f) * 1.2f;
            float sway = Mathf.Sin(_time * 0.45f) * 1.5f * (1f - move01);

            float legSwing = (28f + 14f * run) * move01;
            float armSwing = (22f + 18f * run) * move01;

            // Hips height and pitch per stance.
            float hipH = hipsStandHeight * Mathf.Lerp(1f, 0.62f, _crouch);
            hipH = Mathf.Lerp(hipH, 0.42f, _crawl);
            float bob = Mathf.Abs(c) * 0.035f * move01;
            hips.localPosition = new Vector3(Mathf.Sin(_time * 0.45f) * 0.01f * (1f - move01), hipH + bob, 0f);
            float hipPitch = Mathf.Lerp(8f * run, 70f, _crawl) + 12f * _crouch;
            hips.localRotation = _rHips * Quaternion.Euler(hipPitch, 0f, sway);

            if (spine != null) spine.localRotation = _rSpine * Quaternion.Euler(breath + 10f * _crouch - 5f * _crawl, s * 4f * move01, 0f);
            if (head != null) head.localRotation = _rHead * Quaternion.Euler(Mathf.Lerp(0f, -55f, _crawl) - 6f * _crouch, 0f, 0f);

            // Legs: alternating swing, knees bend on the back swing; crouch bends both knees.
            float crouchKnee = 70f * _crouch;
            float lLeg = s * legSwing, rLeg = -s * legSwing;
            if (_crawl > 0.01f)
            {
                lLeg = Mathf.Lerp(lLeg, 20f + s * 18f * move01, _crawl);
                rLeg = Mathf.Lerp(rLeg, 20f - s * 18f * move01, _crawl);
            }
            if (leftHip != null) leftHip.localRotation = _rLH * Quaternion.Euler(-lLeg - crouchKnee * 0.8f, 0f, 0f);
            if (rightHip != null) rightHip.localRotation = _rRH * Quaternion.Euler(-rLeg - crouchKnee * 0.8f, 0f, 0f);
            float lKnee = Mathf.Max(0f, -c) * 45f * move01 + crouchKnee + 80f * _crawl;
            float rKnee = Mathf.Max(0f, c) * 45f * move01 + crouchKnee + 80f * _crawl;
            if (leftKnee != null) leftKnee.localRotation = _rLK * Quaternion.Euler(lKnee, 0f, 0f);
            if (rightKnee != null) rightKnee.localRotation = _rRK * Quaternion.Euler(rKnee, 0f, 0f);

            // Arms: opposite swing; crawl = arms down to the floor; right arm forward when holding.
            float lArm = -s * armSwing, rArm = s * armSwing;
            if (_crawl > 0.01f)
            {
                lArm = Mathf.Lerp(lArm, -75f - s * 20f * move01, _crawl);
                rArm = Mathf.Lerp(rArm, -75f + s * 20f * move01, _crawl);
            }
            rArm = Mathf.Lerp(rArm, -65f, _hold);
            if (leftShoulder != null) leftShoulder.localRotation = _rLS * Quaternion.Euler(lArm, 0f, -4f);
            if (rightShoulder != null) rightShoulder.localRotation = _rRS * Quaternion.Euler(rArm, 0f, 4f);
            if (leftElbow != null) leftElbow.localRotation = _rLE * Quaternion.Euler(-(15f + 25f * run), 0f, 0f);
            if (rightElbow != null) rightElbow.localRotation = _rRE * Quaternion.Euler(-Mathf.Lerp(15f + 25f * run, 35f, _hold), 0f, 0f);
        }
    }
}
