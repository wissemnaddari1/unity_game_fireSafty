using System.Collections.Generic;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Project.FirstAid
{
    /// <summary>
    /// First-aid pages of the VR wrist menu: every first-aid key of the desktop HUD (victim actions 1-0 / I B R D,
    /// compression Space, call P + dial / give items, MIST hand-over H + 1-4 + Enter, Escape) as buttons that press
    /// the same keys. The pages follow the HUD's state: an open dialog shows its own keys.
    /// </summary>
    public static class FirstAidWristPages
    {
        static readonly Key[] s_ActionKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0, Key.I, Key.B, Key.R, Key.D };
        static readonly Key[] s_Digits = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6 };
        static FirstAidHUD s_Hud;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void Register()
        {
            VRWristMenu.AddPage("victim", "Victime", Victim);
            VRWristMenu.AddPage("help", "Secours", Help);
        }

        static FirstAidHUD Hud => s_Hud != null ? s_Hud : (s_Hud = Object.FindAnyObjectByType<FirstAidHUD>());

        static IList<VRWristMenu.Item> Victim()
        {
            var l = new List<VRWristMenu.Item>();
            var acts = VictimInteraction.Actions;
            for (int i = 0; i < acts.Length && i < s_ActionKeys.Length; i++)
                l.Add(new VRWristMenu.Item { label = Short(FirstAidHUD.ActionName(acts[i])), key = s_ActionKeys[i] });
            l.Add(new VRWristMenu.Item { label = "Compression", key = Key.Space });
            return l;
        }

        static IList<VRWristMenu.Item> Help()
        {
            var l = new List<VRWristMenu.Item>();
            string dialog = Hud != null ? Hud.OpenDialog : "None";
            if (dialog == "Call")
            {
                var call = EmergencyCall.Instance;
                if (call != null && !call.Connected)
                {
                    l.Add(new VRWristMenu.Item { label = "190", key = Key.Digit1 });
                    l.Add(new VRWristMenu.Item { label = "197", key = Key.Digit2 });
                    l.Add(new VRWristMenu.Item { label = "198", key = Key.Digit3 });
                }
                else
                {
                    string[] names = { "Lieu", "Quoi", "Nombre", "État", "Gestes", "Rappel" };
                    for (int i = 0; i < names.Length; i++) l.Add(new VRWristMenu.Item { label = names[i], key = s_Digits[i] });
                    l.Add(new VRWristMenu.Item { label = "Raccrocher", key = Key.Enter });
                }
                l.Add(new VRWristMenu.Item { label = "Fermer", key = Key.Escape });
            }
            else if (dialog == "Handover")
            {
                string[] mist = { "M", "I", "S", "T" };
                var on = Hud.Mist;
                for (int i = 0; i < 4; i++) l.Add(new VRWristMenu.Item { label = mist[i] + (on[i] ? " ✓" : ""), key = s_Digits[i] });
                l.Add(new VRWristMenu.Item { label = "Transmettre", key = Key.Enter });
                l.Add(new VRWristMenu.Item { label = "Fermer", key = Key.Escape });
            }
            else
            {
                l.Add(new VRWristMenu.Item { label = "Appel (P)", key = Key.P });
                if (VRPhone.Instance != null) l.Add(new VRWristMenu.Item { label = "Téléphone en main", action = () => { if (VRPhone.Instance != null) VRPhone.Instance.TakeInHand(); } });
                l.Add(new VRWristMenu.Item { label = "Bilan MIST (H)", key = Key.H });
            }
            return l;
        }

        static string Short(string s)
        {
            int cut = s.IndexOfAny(new[] { '(', ':' });
            if (cut > 4) s = s.Substring(0, cut);
            return s.Trim();
        }
    }
}
