using System.Collections.Generic;
using Project.Core;
using Project.Fire;
using Project.FS.XR;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Project.EditorTools
{
    /// <summary>
    /// Building safety installations (FS-T1 interactables + FS-T4 environment): manual call point,
    /// electrical distribution board with main isolator, gas isolation valve, smoke detectors, sprinkler
    /// heads, alarm bells, visual beacons, safety signage (ISO 7010 style, FR / EN / AR text), fire doors
    /// with closer, vision panel, push bar and "keep shut" sign. Prefabs + placement helpers.
    /// </summary>
    public static class FacilityKit
    {
        public enum SignKind { ExitLeft, ExitRight, ExitDown, Extinguisher, CallPoint, Blanket, FirstAid, AED, Assembly, NoLift }

        static Dictionary<SignKind, Material> s_SignMats;
        public static readonly List<Renderer> ExitSignRenderers = new List<Renderer>();
        public static readonly List<Renderer> BeaconRenderers = new List<Renderer>();
        public static readonly List<Light> BeaconLights = new List<Light>();
        public static readonly List<AudioSource> Bells = new List<AudioSource>();

        public static void ResetCollections()
        {
            ExitSignRenderers.Clear(); BeaconRenderers.Clear(); BeaconLights.Clear(); Bells.Clear();
        }

        static Material White => EditorKit.Mat("Fac_WhitePlastic", new Color(0.94f, 0.94f, 0.92f), 0.45f);
        static Material Steel => EditorKit.Mat("Ext_Steel", new Color(0.75f, 0.76f, 0.78f), 0.75f, 0.9f);
        static Material Red => EditorKit.Mat("Fac_RedPlastic", new Color(0.78f, 0.05f, 0.05f), 0.55f);

        public static void BuildPrefabs(Dictionary<string, EquipmentDefinition> defs)
        {
            s_SignMats = null;
            BuildCallPoint(defs["callpoint"]);
            BuildDistributionBoard(defs["isolator"]);
            BuildGasValve(defs["gasvalve"]);
        }

        // ------------------------------------------------------------------ signs

        static Material SignMat(SignKind k)
        {
            if (s_SignMats == null) s_SignMats = new Dictionary<SignKind, Material>();
            if (s_SignMats.TryGetValue(k, out var m) && m != null) return m;
            Texture2D tex;
            switch (k)
            {
                case SignKind.ExitLeft: tex = SignArt.Exit(true); break;
                case SignKind.ExitRight: tex = SignArt.Exit(false); break;
                case SignKind.ExitDown: tex = SignArt.ExitDown(); break;
                case SignKind.Extinguisher: tex = SignArt.ExtinguisherSign(); break;
                case SignKind.CallPoint: tex = SignArt.CallPointSign(); break;
                case SignKind.Blanket: tex = SignArt.BlanketSign(); break;
                case SignKind.FirstAid: tex = SignArt.FirstAidSign(); break;
                case SignKind.AED: tex = SignArt.AedSign(); break;
                case SignKind.Assembly: tex = SignArt.AssemblyPointSign(); break;
                default: tex = SignArt.NoLiftSign(); break;
            }
            bool exit = k == SignKind.ExitLeft || k == SignKind.ExitRight || k == SignKind.ExitDown;
            // Photoluminescent / lit signs: a little emission so they read in smoke and darkness.
            m = EquipmentBuilder.TexMat("Sign_" + k, tex, 0.3f, exit ? new Color(1.6f, 1.6f, 1.6f) : new Color(0.25f, 0.25f, 0.25f));
            s_SignMats[k] = m;
            return m;
        }

        static (string fr, string en, string ar) SignText(SignKind k)
        {
            switch (k)
            {
                case SignKind.ExitLeft:
                case SignKind.ExitRight:
                case SignKind.ExitDown: return ("SORTIE DE SECOURS", "EMERGENCY EXIT", "مخرج الطوارئ");
                case SignKind.Extinguisher: return ("EXTINCTEUR", "FIRE EXTINGUISHER", "مطفأة حريق");
                case SignKind.CallPoint: return ("ALARME INCENDIE", "FIRE ALARM", "إنذار الحريق");
                case SignKind.Blanket: return ("COUVERTURE ANTI-FEU", "FIRE BLANKET", "بطانية الحريق");
                case SignKind.FirstAid: return ("PREMIERS SECOURS", "FIRST AID", "الإسعافات الأولية");
                case SignKind.AED: return ("DÉFIBRILLATEUR", "AED", "جهاز إزالة الرجفان");
                case SignKind.Assembly: return ("POINT DE RASSEMBLEMENT", "ASSEMBLY POINT", "نقطة التجمع");
                default: return ("NE PAS UTILISER L'ASCENSEUR EN CAS D'INCENDIE", "DO NOT USE LIFT IN CASE OF FIRE", "لا تستعمل المصعد في حالة الحريق");
            }
        }

        /// <summary>Wall-mounted sign panel facing +Z of 'rotation' (out of the wall), with FR/EN/AR caption.</summary>
        /// <summary>Lightning-bolt icon (three black strokes) for the electrical warning plate.</summary>
        static void BoltIcon(Transform parent, Vector3 pos)
        {
            var ink = EditorKit.Mat("Fac_LabelInk", new Color(0.08f, 0.08f, 0.08f), 0.4f);
            var bolt = EditorKit.Pivot("BoltIcon", parent, pos);
            EditorKit.Part("A", PrimitiveType.Cube, bolt, new Vector3(0.003f, 0.008f, 0f), new Vector3(0.005f, 0.02f, 0.001f), ink, new Vector3(0f, 0f, 28f));
            EditorKit.Part("B", PrimitiveType.Cube, bolt, new Vector3(0f, 0f, 0f), new Vector3(0.016f, 0.005f, 0.001f), ink, new Vector3(0f, 0f, 12f));
            EditorKit.Part("C", PrimitiveType.Cube, bolt, new Vector3(-0.003f, -0.008f, 0f), new Vector3(0.005f, 0.02f, 0.001f), ink, new Vector3(0f, 0f, 28f));
        }

        public static GameObject WallSign(Transform parent, string name, SignKind kind, Vector3 localPos, Quaternion localRot, float height, bool caption = true)
        {
            bool wide = kind == SignKind.ExitLeft || kind == SignKind.ExitRight || kind == SignKind.ExitDown;
            float w = wide ? height * 2f : height;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            var panel = EditorKit.Part("Panel", PrimitiveType.Quad, go.transform, new Vector3(0f, 0f, 0.004f), new Vector3(w, height, 1f), SignMat(kind), new Vector3(0f, 180f, 0f), false, false);
            panel.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            float capH = caption ? 0.09f : 0f;
            EditorKit.Part("Backing", PrimitiveType.Cube, go.transform, new Vector3(0f, -capH * 0.5f, 0.001f), new Vector3(Mathf.Max(w, caption ? Mathf.Max(w * 1.6f, 0.35f) : w) + 0.01f, height + capH + 0.01f, 0.003f), White, null, false, false);
            if (wide) ExitSignRenderers.Add(panel.GetComponent<Renderer>());
            if (caption)
            {
                var t = SignText(kind);
                TextKit.Label(go.transform, "Caption", t.fr + "  •  " + t.en + "\n" + ArabicShaper.Shape(t.ar),
                    new Vector3(0f, -height * 0.5f - 0.035f, 0.006f), new Vector3(0f, 180f, 0f), Mathf.Max(0.012f, height * 0.09f),
                    new Color(0.12f, 0.12f, 0.12f), Mathf.Max(w * 1.6f, 0.35f), 0.07f);
            }
            return go;
        }

        /// <summary>Ceiling-hung lit exit sign box (double-sided), 2.3-2.5 m high.</summary>
        public static GameObject HangingExitSign(Transform parent, Vector3 worldPos, Quaternion rot, bool arrowLeft, float ceilingY) =>
            HangingExitSign(parent, worldPos, rot, arrowLeft ? SignKind.ExitLeft : SignKind.ExitRight, arrowLeft ? SignKind.ExitRight : SignKind.ExitLeft, ceilingY);

        /// <summary>Hanging sign with explicit artwork per face (front = local -Z side).</summary>
        public static GameObject HangingExitSign(Transform parent, Vector3 worldPos, Quaternion rot, SignKind front, SignKind back, float ceilingY)
        {
            var go = new GameObject("ExitSign_Hanging");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(worldPos, rot);
            var box = new GameObject("LightBox");
            box.transform.SetParent(go.transform, false);
            box.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.RoundedBox(new Vector3(0.42f, 0.22f, 0.06f), 0.012f), "M_ExitBox");
            box.AddComponent<MeshRenderer>().sharedMaterial = White;
            var frontQ = EditorKit.Part("Front", PrimitiveType.Quad, go.transform, new Vector3(0f, 0f, -0.031f), new Vector3(0.38f, 0.19f, 1f), SignMat(front), null, false, false);
            var backQ = EditorKit.Part("Back", PrimitiveType.Quad, go.transform, new Vector3(0f, 0f, 0.031f), new Vector3(0.38f, 0.19f, 1f), SignMat(back), new Vector3(0f, 180f, 0f), false, false);
            ExitSignRenderers.Add(frontQ.GetComponent<Renderer>());
            ExitSignRenderers.Add(backQ.GetComponent<Renderer>());
            float drop = Mathf.Max(0.05f, ceilingY - worldPos.y - 0.11f);
            EditorKit.Part("RodL", PrimitiveType.Cylinder, go.transform, new Vector3(-0.15f, 0.11f + drop * 0.5f, 0f), new Vector3(0.006f, drop * 0.5f, 0.006f), Steel, null, false, false);
            EditorKit.Part("RodR", PrimitiveType.Cylinder, go.transform, new Vector3(0.15f, 0.11f + drop * 0.5f, 0f), new Vector3(0.006f, drop * 0.5f, 0.006f), Steel, null, false, false);
            var l = new GameObject("Glow").AddComponent<Light>();
            l.transform.SetParent(go.transform, false);
            l.transform.localPosition = new Vector3(0f, -0.2f, 0f);
            l.type = LightType.Point; l.range = 1.2f; l.intensity = 0.1f; l.color = new Color(0.4f, 1f, 0.6f);
            l.shadows = LightShadows.None; l.lightmapBakeType = LightmapBakeType.Mixed;
            return go;
        }

        // ------------------------------------------------------------------ call point

        static void BuildCallPoint(EquipmentDefinition def)
        {
            var root = new GameObject("CallPoint");
            try
            {
                var body = new GameObject("Body");
                body.transform.SetParent(root.transform, false);
                body.transform.localPosition = new Vector3(0f, 0f, 0.028f);
                body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                body.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.RoundedBox(new Vector3(0.095f, 0.055f, 0.095f), 0.01f), "M_CallPointBody");
                body.AddComponent<MeshRenderer>().sharedMaterial = Red;
                EditorKit.Part("Frame", PrimitiveType.Cube, root.transform, new Vector3(0f, 0f, 0.0565f), new Vector3(0.068f, 0.068f, 0.003f), White);
                var element = EditorKit.Pivot("Element", root.transform, new Vector3(0f, 0f, 0.058f));
                var glassMat = EditorKit.Mat("Fac_CallGlass", new Color(0.85f, 0.95f, 1f, 0.45f), 0.95f);
                MaterialLibraryBuilder.ApplyMode(glassMat, MaterialLibraryBuilder.Mode.Glass);
                var intact = EditorKit.Part("GlassIntact", PrimitiveType.Cube, element, Vector3.zero, new Vector3(0.056f, 0.056f, 0.0025f), glassMat);
                var broken = new GameObject("GlassBroken");
                broken.transform.SetParent(element, false);
                for (int i = 0; i < 5; i++)
                {
                    float a = i * 72f;
                    EditorKit.Part("Shard" + i, PrimitiveType.Quad, broken.transform,
                        new Vector3(Mathf.Cos(a * Mathf.Deg2Rad) * 0.017f, Mathf.Sin(a * Mathf.Deg2Rad) * 0.017f, -0.002f),
                        new Vector3(0.02f, 0.012f, 1f), glassMat, new Vector3(0f, 180f, a + 20f), false, false);
                }
                // House pictogram (hand pushing) approximated with the call point sign on the element.
                EditorKit.Part("Icon", PrimitiveType.Quad, element, new Vector3(0f, 0f, 0.0015f), new Vector3(0.045f, 0.045f, 1f), SignMat(SignKind.CallPoint), new Vector3(0f, 180f, 0f), false, false);
                var led = EditorKit.Part("LED", PrimitiveType.Sphere, root.transform, new Vector3(0.036f, -0.036f, 0.057f), new Vector3(0.006f, 0.006f, 0.004f),
                    EditorKit.Mat("Fac_LedRed", new Color(0.5f, 0.05f, 0.05f), 0.8f, 0f, Color.black));
                TextKit.Label(root.transform, "Text", "FEU • FIRE • " + ArabicShaper.Shape("حريق"), new Vector3(0f, 0.04f, 0.058f), new Vector3(0f, 180f, 0f), 0.009f, Color.white, 0.09f, 0.015f);
                TextKit.Label(root.transform, "Push", "APPUYER ICI / PUSH HERE", new Vector3(0f, -0.043f, 0.058f), new Vector3(0f, 180f, 0f), 0.0055f, Color.white, 0.09f, 0.01f);
                var col = root.AddComponent<BoxCollider>();
                col.center = new Vector3(0f, 0f, 0.035f); col.size = new Vector3(0.1f, 0.1f, 0.07f);
                var src = root.AddComponent<AudioSource>(); src.playOnAwake = false; src.spatialBlend = 1f;
                var cp = root.AddComponent<CallPoint>();
                EditorKit.Wire(cp, "definition", def);
                EditorKit.SetBool(cp, "grabbable", false);
                EditorKit.Wire(cp, "glassElement", element);
                EditorKit.Wire(cp, "glassIntact", intact);
                EditorKit.Wire(cp, "glassBroken", broken);
                EditorKit.Wire(cp, "led", led.GetComponent<Renderer>());
                EditorKit.Wire(cp, "audioSource", src);
                EditorKit.Wire(cp, "breakClip", AssetDatabase.LoadAssetAtPath<AudioClip>(ProceduralMedia.AudioDir + "/SFX_GlassBreak.wav"));
                var hint = root.AddComponent<HandPoseHint>(); hint.pose = HandPoseHint.Pose.Press;
                root.AddComponent<XRSimpleInteractable>();
                root.AddComponent<XRInteractableBridge>();
                SetLayer(root, "Interactable");
                PrefabUtility.SaveAsPrefabAsset(root, EquipmentBuilder.PrefabDir + "/CallPoint.prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }

        // ------------------------------------------------------------------ distribution board

        static void BuildDistributionBoard(EquipmentDefinition def)
        {
            var root = new GameObject("DistributionBoard");
            try
            {
                var grey = EditorKit.Mat("Fac_CabinetGrey", new Color(0.78f, 0.79f, 0.8f), 0.45f, 0.4f);
                var dark = EditorKit.Mat("Fac_DarkPlastic", new Color(0.12f, 0.12f, 0.13f), 0.4f);
                var yellow = EditorKit.Mat("Fac_IsolatorYellow", new Color(0.98f, 0.8f, 0.05f), 0.5f);
                var shell = new GameObject("Cabinet");
                shell.transform.SetParent(root.transform, false);
                shell.transform.localPosition = new Vector3(0f, 1.4f, 0.11f);
                shell.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.RoundedBox(new Vector3(0.7f, 0.9f, 0.2f), 0.015f), "M_Cabinet");
                shell.AddComponent<MeshRenderer>().sharedMaterial = grey;
                // Open door (hinged left, 110°) showing breaker rows.
                var hinge = EditorKit.Pivot("DoorHinge", root.transform, new Vector3(-0.35f, 1.4f, 0.21f), new Vector3(0f, -110f, 0f));
                EditorKit.Part("Door", PrimitiveType.Cube, hinge, new Vector3(0.35f, 0f, 0.008f), new Vector3(0.7f, 0.9f, 0.016f), grey);
                EditorKit.Part("Inner", PrimitiveType.Cube, root.transform, new Vector3(0f, 1.4f, 0.205f), new Vector3(0.64f, 0.84f, 0.01f), EditorKit.Mat("Fac_PanelWhite", new Color(0.9f, 0.9f, 0.88f), 0.3f));
                var breakerMat = EditorKit.Mat("Fac_BreakerWhite", new Color(0.96f, 0.96f, 0.95f), 0.5f);
                for (int row = 0; row < 3; row++)
                {
                    float y = 1.6f - row * 0.2f;
                    EditorKit.Part("Rail" + row, PrimitiveType.Cube, root.transform, new Vector3(0f, y, 0.212f), new Vector3(0.58f, 0.035f, 0.006f), Steel);
                    for (int i = 0; i < 12; i++)
                    {
                        float x = -0.26f + i * 0.0475f;
                        EditorKit.Part($"Breaker{row}_{i}", PrimitiveType.Cube, root.transform, new Vector3(x, y, 0.245f), new Vector3(0.017f, 0.09f, 0.06f), breakerMat);
                        EditorKit.Part($"Toggle{row}_{i}", PrimitiveType.Cube, root.transform, new Vector3(x, y + 0.012f, 0.278f), new Vector3(0.008f, 0.02f, 0.012f), i % 4 == 0 ? Red : dark);
                    }
                }
                TextKit.Label(root.transform, "Circuits", "ÉCLAIRAGE   •   PRISES BUREAUX   •   CUISINE   •   SERVEUR", new Vector3(0f, 1.71f, 0.212f), new Vector3(0f, 180f, 0f), 0.012f, new Color(0.1f, 0.1f, 0.1f), 0.6f, 0.02f);
                // Main isolator: yellow plate + red rotary handle on the right side of the cabinet face.
                var isolator = new GameObject("MainIsolator");
                isolator.transform.SetParent(root.transform, false);
                isolator.transform.localPosition = new Vector3(0.48f, 1.45f, 0.0f);
                EditorKit.Part("Plate", PrimitiveType.Cube, isolator.transform, new Vector3(0f, 0f, 0.05f), new Vector3(0.18f, 0.22f, 0.1f), grey);
                EditorKit.Part("Yellow", PrimitiveType.Cube, isolator.transform, new Vector3(0f, 0f, 0.101f), new Vector3(0.14f, 0.14f, 0.004f), yellow);
                var handle = EditorKit.Pivot("Handle", isolator.transform, new Vector3(0f, 0f, 0.105f));
                EditorKit.Part("Knob", PrimitiveType.Cylinder, handle, new Vector3(0f, 0f, 0.012f), new Vector3(0.05f, 0.012f, 0.05f), Red, new Vector3(90f, 0f, 0f));
                EditorKit.Part("Bar", PrimitiveType.Cube, handle, new Vector3(0f, 0f, 0.03f), new Vector3(0.11f, 0.026f, 0.025f), Red);
                var lamp = EditorKit.Part("OnLamp", PrimitiveType.Sphere, isolator.transform, new Vector3(0f, 0.09f, 0.105f), new Vector3(0.015f, 0.015f, 0.01f),
                    EditorKit.Mat("Fac_LedGreen", new Color(0.1f, 0.6f, 0.2f), 0.8f, 0f, new Color(0.2f, 2f, 0.4f)));
                TextKit.Label(isolator.transform, "Lbl", "0      I\nCOUPURE GÉNÉRALE\nMAIN SWITCH\n" + ArabicShaper.Shape("القاطع الرئيسي"), new Vector3(0f, -0.075f, 0.106f), new Vector3(0f, 180f, 0f), 0.0085f, new Color(0.1f, 0.1f, 0.1f), 0.17f, 0.07f);
                var warn = EditorKit.Part("Warning", PrimitiveType.Quad, root.transform, new Vector3(0f, 1.95f, 0.11f), new Vector3(0.18f, 0.16f, 1f), EditorKit.Mat("Fac_WarnYellow", new Color(0.98f, 0.8f, 0.05f), 0.3f), new Vector3(0f, 180f, 0f), false, false);
                BoltIcon(root.transform, new Vector3(0.066f, 1.975f, 0.1135f));
                TextKit.Label(root.transform, "WarnText", "DANGER ÉLECTRIQUE\nTGBT", new Vector3(0f, 1.95f, 0.113f), new Vector3(0f, 180f, 0f), 0.013f, Color.black, 0.17f, 0.05f);
                var col = isolator.AddComponent<BoxCollider>();
                col.center = new Vector3(0f, 0f, 0.08f); col.size = new Vector3(0.2f, 0.24f, 0.16f);
                var src = isolator.AddComponent<AudioSource>(); src.playOnAwake = false; src.spatialBlend = 1f;
                src.clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/Imported/Kenney/ImpactSounds/Audio/impactMetal_heavy_000.ogg");
                var pi = isolator.AddComponent<PowerIsolator>();
                EditorKit.Wire(pi, "definition", def);
                EditorKit.SetBool(pi, "grabbable", false);
                EditorKit.Wire(pi, "handle", handle);
                EditorKit.Wire(pi, "onLamp", lamp.GetComponent<Renderer>());
                EditorKit.Wire(pi, "audioSource", src);
                isolator.AddComponent<HandPoseHint>().pose = HandPoseHint.Pose.PowerGrip;
                isolator.AddComponent<XRSimpleInteractable>();
                isolator.AddComponent<XRInteractableBridge>();
                SetLayer(isolator, "Interactable");
                PrefabUtility.SaveAsPrefabAsset(root, EquipmentBuilder.PrefabDir + "/DistributionBoard.prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }

        /// <summary>Sets which power circuits a placed board's main isolator cuts.</summary>
        public static void SetIsolatorCircuits(GameObject board, int[] circuits)
        {
            var pi = board.GetComponentInChildren<PowerIsolator>();
            if (pi == null) return;
            var so = new SerializedObject(pi);
            var p = so.FindProperty("circuits");
            p.arraySize = circuits.Length;
            for (int i = 0; i < circuits.Length; i++) p.GetArrayElementAtIndex(i).intValue = circuits[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ------------------------------------------------------------------ gas valve

        static void BuildGasValve(EquipmentDefinition def)
        {
            var root = new GameObject("GasValve");
            try
            {
                var gasYellow = EditorKit.Mat("Fac_GasPipeYellow", new Color(0.95f, 0.78f, 0.1f), 0.55f, 0.3f);
                var brass = EditorKit.Mat("Fac_Brass", new Color(0.78f, 0.6f, 0.25f), 0.7f, 0.9f);
                var pipe = new GameObject("Pipe");
                pipe.transform.SetParent(root.transform, false);
                pipe.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.Tube(new[]
                {
                    new Vector3(0f, 0.2f, 0.04f), new Vector3(0f, 1.0f, 0.04f), new Vector3(0f, 1.15f, 0.04f), new Vector3(0f, 1.25f, 0.06f), new Vector3(0f, 1.3f, 0.2f)
                }, 0.014f, 12, 4), "M_GasPipe");
                pipe.AddComponent<MeshRenderer>().sharedMaterial = gasYellow;
                EditorKit.Part("ValveBody", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 1.0f, 0.04f), new Vector3(0.04f, 0.035f, 0.04f), brass);
                var handle = EditorKit.Pivot("Handle", root.transform, new Vector3(0f, 1.0f, 0.065f));
                EditorKit.Part("Lever", PrimitiveType.Cube, handle, new Vector3(0f, 0.05f, 0f), new Vector3(0.022f, 0.12f, 0.012f), Red);
                TextKit.Label(root.transform, "Lbl", "GAZ • GAS • " + ArabicShaper.Shape("غاز") + "\nFERMÉ / CLOSED :   ", new Vector3(0f, 0.88f, 0.06f), new Vector3(0f, 180f, 0f), 0.012f, new Color(0.1f, 0.1f, 0.1f), 0.15f, 0.04f);
                EditorKit.Part("LblPlate", PrimitiveType.Cube, root.transform, new Vector3(0f, 0.88f, 0.058f), new Vector3(0.16f, 0.05f, 0.003f), gasYellow);
                // "Closed = lever across the pipe" drawn as an icon (pipe bar + lever bar at right angles).
                var ink = EditorKit.Mat("Fac_LabelInk", new Color(0.08f, 0.08f, 0.08f), 0.4f);
                EditorKit.Part("IconPipe", PrimitiveType.Cube, root.transform, new Vector3(-0.058f, 0.872f, 0.0605f), new Vector3(0.022f, 0.004f, 0.001f), ink);
                EditorKit.Part("IconLever", PrimitiveType.Cube, root.transform, new Vector3(-0.058f, 0.872f, 0.0607f), new Vector3(0.004f, 0.014f, 0.001f), Red);
                var col = root.AddComponent<BoxCollider>();
                col.center = new Vector3(0f, 1.02f, 0.07f); col.size = new Vector3(0.26f, 0.22f, 0.08f); // covers the lever along and across the pipe
                var src = root.AddComponent<AudioSource>(); src.playOnAwake = false; src.spatialBlend = 1f;
                src.clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/Imported/Kenney/ImpactSounds/Audio/impactMetal_medium_000.ogg");
                var gv = root.AddComponent<GasValve>();
                EditorKit.Wire(gv, "definition", def);
                EditorKit.SetBool(gv, "grabbable", false);
                EditorKit.Wire(gv, "handle", handle);
                EditorKit.Wire(gv, "audioSource", src);
                root.AddComponent<XRSimpleInteractable>();
                root.AddComponent<XRInteractableBridge>();
                SetLayer(root, "Interactable");
                PrefabUtility.SaveAsPrefabAsset(root, EquipmentBuilder.PrefabDir + "/GasValve.prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }

        // ------------------------------------------------------------------ alarm chain devices

        public static SmokeDetector Detector(Transform p, Vector3 worldPos, FireRoom room)
        {
            var go = new GameObject("SmokeDetector");
            go.transform.SetParent(p, false);
            go.transform.position = worldPos;
            var body = new GameObject("Body");
            body.transform.SetParent(go.transform, false);
            body.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.Lathe(new[]
            {
                new Vector2(0.06f, 0f), new Vector2(0.062f, -0.012f), new Vector2(0.058f, -0.03f), new Vector2(0.045f, -0.045f), new Vector2(0.03f, -0.05f), new Vector2(0f, -0.052f)
            }, 32, false, false), "M_Detector");
            body.AddComponent<MeshRenderer>().sharedMaterial = White;
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f * Mathf.Deg2Rad;
                EditorKit.Part("Vent" + i, PrimitiveType.Cube, go.transform, new Vector3(Mathf.Cos(a) * 0.05f, -0.025f, Mathf.Sin(a) * 0.05f), new Vector3(0.012f, 0.012f, 0.004f),
                    EditorKit.Mat("Fac_DarkGap", new Color(0.2f, 0.2f, 0.2f), 0.2f), new Vector3(0f, -i * 45f + 90f, 0f), false, false);
            }
            var led = EditorKit.Part("LED", PrimitiveType.Sphere, go.transform, new Vector3(0.025f, -0.05f, 0f), new Vector3(0.007f, 0.007f, 0.007f),
                EditorKit.Mat("Fac_LedRed", new Color(0.5f, 0.05f, 0.05f), 0.8f, 0f, Color.black), null, false, false);
            var d = go.AddComponent<SmokeDetector>();
            EditorKit.Wire(d, "room", room);
            EditorKit.Wire(d, "led", led.GetComponent<Renderer>());
            return d;
        }

        public static void Sprinkler(Transform p, Vector3 worldPos, FireRoom room)
        {
            var go = new GameObject("SprinklerHead");
            go.transform.SetParent(p, false);
            go.transform.position = worldPos;
            var chrome = EditorKit.Mat("Fac_Chrome", new Color(0.85f, 0.85f, 0.87f), 0.9f, 1f);
            EditorKit.Part("Escutcheon", PrimitiveType.Cylinder, go.transform, new Vector3(0f, -0.003f, 0f), new Vector3(0.06f, 0.003f, 0.06f), chrome, null, false, false);
            EditorKit.Part("Body", PrimitiveType.Cylinder, go.transform, new Vector3(0f, -0.02f, 0f), new Vector3(0.02f, 0.015f, 0.02f), chrome, null, false, false);
            EditorKit.Part("ArmL", PrimitiveType.Cube, go.transform, new Vector3(-0.009f, -0.04f, 0f), new Vector3(0.003f, 0.03f, 0.004f), chrome, null, false, false);
            EditorKit.Part("ArmR", PrimitiveType.Cube, go.transform, new Vector3(0.009f, -0.04f, 0f), new Vector3(0.003f, 0.03f, 0.004f), chrome, null, false, false);
            EditorKit.Part("Deflector", PrimitiveType.Cylinder, go.transform, new Vector3(0f, -0.057f, 0f), new Vector3(0.035f, 0.0015f, 0.035f), chrome, null, false, false);
            EditorKit.Part("Bulb", PrimitiveType.Capsule, go.transform, new Vector3(0f, -0.04f, 0f), new Vector3(0.005f, 0.01f, 0.005f),
                EditorKit.Mat("Fac_BulbRed", new Color(0.9f, 0.1f, 0.05f, 0.8f), 0.95f), null, false, false);
            var steam = AssetDatabase.LoadAssetAtPath<Material>(FireAssetsBuilder.MatDir + "/FX_Steam.mat");
            var spray = FireAssetsBuilder.MakePS("Spray", go.transform, steam);
            var main = spray.main;
            main.playOnAwake = false;
            main.startLifetime = 0.8f; main.startSpeed = 3.5f; main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
            main.gravityModifier = 1f; main.maxParticles = 400;
            var em = spray.emission; em.rateOverTime = 250f;
            var sh = spray.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 70f; sh.radius = 0.02f; sh.rotation = new Vector3(90f, 0f, 0f);
            spray.Stop();
            var src = go.AddComponent<AudioSource>();
            src.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(ProceduralMedia.AudioDir + "/SFX_Water_Sizzle_Loop.wav");
            src.loop = true; src.playOnAwake = false; src.spatialBlend = 1f; src.maxDistance = 15f;
            var s = go.AddComponent<Project.Fire.Sprinkler>();
            EditorKit.Wire(s, "room", room);
            EditorKit.Wire(s, "spray", spray);
            EditorKit.Wire(s, "sprayAudio", src);
            EditorKit.SetBool(s, "enabledInScenario", false);
        }

        public static void AlarmSounder(Transform p, Vector3 worldPos, Quaternion rot)
        {
            var go = new GameObject("AlarmSounderBeacon");
            go.transform.SetParent(p, false);
            go.transform.SetPositionAndRotation(worldPos, rot);
            var gong = new GameObject("Bell");
            gong.transform.SetParent(go.transform, false);
            gong.transform.localPosition = new Vector3(0f, 0f, 0.0f);
            gong.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            gong.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.Lathe(new[]
            {
                new Vector2(0f, 0f), new Vector2(0.09f, 0f), new Vector2(0.1f, 0.01f), new Vector2(0.095f, 0.035f), new Vector2(0.06f, 0.06f), new Vector2(0f, 0.065f)
            }, 36, false, false), "M_BellGong");
            gong.AddComponent<MeshRenderer>().sharedMaterial = Red;
            EditorKit.Part("Striker", PrimitiveType.Cylinder, go.transform, new Vector3(0f, -0.11f, 0.03f), new Vector3(0.025f, 0.02f, 0.025f), EditorKit.Mat("Fac_DarkPlastic", new Color(0.12f, 0.12f, 0.13f), 0.4f), new Vector3(90f, 0f, 0f));
            var src = go.AddComponent<AudioSource>();
            src.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(ProceduralMedia.AudioDir + "/SFX_FireAlarmBell_Loop.wav");
            src.loop = true; src.playOnAwake = false; src.spatialBlend = 0.85f; src.minDistance = 3f; src.maxDistance = 40f; src.volume = 0.8f;
            Bells.Add(src);
            // Beacon above the bell.
            var lens = new GameObject("BeaconLens");
            lens.transform.SetParent(go.transform, false);
            lens.transform.localPosition = new Vector3(0f, 0.15f, 0.04f);
            lens.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            lens.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.Lathe(new[]
            {
                new Vector2(0f, 0f), new Vector2(0.04f, 0f), new Vector2(0.04f, 0.04f), new Vector2(0.03f, 0.065f), new Vector2(0f, 0.075f)
            }, 24, false, false), "M_BeaconLens");
            var lensMat = EditorKit.Mat("Fac_BeaconLens", new Color(0.9f, 0.15f, 0.1f), 0.9f, 0f, Color.black);
            lens.AddComponent<MeshRenderer>().sharedMaterial = lensMat;
            BeaconRenderers.Add(lens.GetComponent<Renderer>());
            var l = new GameObject("BeaconLight").AddComponent<Light>();
            l.transform.SetParent(go.transform, false);
            l.transform.localPosition = new Vector3(0f, 0.15f, 0.2f);
            l.type = LightType.Point; l.range = 6f; l.intensity = 2.5f; l.color = new Color(1f, 0.15f, 0.08f); l.enabled = false; l.shadows = LightShadows.None;
            BeaconLights.Add(l);
        }

        /// <summary>Wires the alarm chain collected while building (bells, beacons, exit signs) to an AlarmSystem.</summary>
        public static void WireAlarm(AlarmSystem alarm, PowerSystem power)
        {
            EditorKit.WireArray(alarm, "bells", Bells.ToArray());
            EditorKit.WireArray(alarm, "beaconLights", BeaconLights.ToArray());
            EditorKit.WireArray(alarm, "beaconRenderers", BeaconRenderers.ToArray());
            EditorKit.WireArray(alarm, "exitSigns", ExitSignRenderers.ToArray());
            EditorKit.Wire(alarm, "power", power);
            var so = new SerializedObject(alarm);
            var c = so.FindProperty("exitSignColor");
            if (c != null) { c.colorValue = new Color(1.5f, 1.5f, 1.5f); so.ApplyModifiedPropertiesWithoutUndo(); }
        }

        // ------------------------------------------------------------------ doors

        /// <summary>
        /// Door set in a wall opening: frame, leaf (hinge at hingeWorld, closed along +X of 'yaw'), vision panel,
        /// lever / push bar, kick plate, overhead closer and "keep shut" sign for fire doors.
        /// Interactive (FireDoor) and coupled to the fire simulation (FireDoorLink).
        /// </summary>
        public static FireDoorLink Door(Transform parent, string name, Vector3 hingeWorld, float yaw, float width, FireRoom a, FireRoom b,
            bool fireDoor, bool pushBar = false, float height = 2.1f, float startOpenDeg = 0f, Material leafMat = null)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(hingeWorld, Quaternion.Euler(0f, yaw, 0f));
            var frameMat = EditorKit.Mat("Door_FrameGrey", new Color(0.32f, 0.33f, 0.35f), 0.5f, 0.6f);
            leafMat = leafMat != null ? leafMat : (fireDoor ? EditorKit.Mat("Door_LeafRedOak", new Color(0.55f, 0.36f, 0.22f), 0.45f, 0f, Color.black)
                                                             : EditorKit.Mat("Door_LeafLight", new Color(0.86f, 0.84f, 0.8f), 0.45f, 0f, Color.black));
            float t = 0.05f;
            EditorKit.Part("FrameL", PrimitiveType.Cube, root.transform, new Vector3(-0.03f, height * 0.5f, 0f), new Vector3(0.06f, height + 0.06f, 0.14f), frameMat);
            EditorKit.Part("FrameR", PrimitiveType.Cube, root.transform, new Vector3(width + 0.03f, height * 0.5f, 0f), new Vector3(0.06f, height + 0.06f, 0.14f), frameMat);
            EditorKit.Part("FrameTop", PrimitiveType.Cube, root.transform, new Vector3(width * 0.5f, height + 0.03f, 0f), new Vector3(width + 0.12f, 0.06f, 0.14f), frameMat);
            var hinge = EditorKit.Pivot("Hinge", root.transform, Vector3.zero, new Vector3(0f, startOpenDeg, 0f));
            var leaf = new GameObject("Leaf");
            leaf.transform.SetParent(hinge, false);
            leaf.transform.localPosition = new Vector3(width * 0.5f, height * 0.5f, 0f);
            leaf.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.RoundedBox(new Vector3(width - 0.01f, height - 0.02f, t), 0.004f, 2), "M_DoorLeaf_" + Mathf.RoundToInt(width * 100));
            var leafR = leaf.AddComponent<MeshRenderer>();
            leafR.sharedMaterial = leafMat;
            var leafCol = leaf.AddComponent<BoxCollider>();
            leafCol.size = new Vector3(width - 0.01f, height - 0.02f, t);
            var heat = new List<Renderer> { leafR };
            // Vision panel (wired glass on fire doors).
            var glass = EditorKit.Mat("Door_Glass", new Color(0.75f, 0.85f, 0.9f, 0.3f), 0.95f);
            MaterialLibraryBuilder.ApplyMode(glass, MaterialLibraryBuilder.Mode.Glass);
            EditorKit.Part("VisionPanel", PrimitiveType.Cube, leaf.transform, new Vector3(width * 0.12f, height * 0.18f, 0f), new Vector3(0.18f, 0.6f, t + 0.004f), glass);
            EditorKit.Part("VisionFrame", PrimitiveType.Cube, leaf.transform, new Vector3(width * 0.12f, height * 0.18f, 0f), new Vector3(0.22f, 0.64f, t + 0.002f), frameMat);
            var steel = Steel;
            Transform handle;
            if (pushBar)
            {
                handle = EditorKit.Pivot("PushBar", leaf.transform, new Vector3(0f, -height * 0.5f + 1.0f, -t * 0.5f - 0.05f));
                EditorKit.Part("Bar", PrimitiveType.Cylinder, handle, Vector3.zero, new Vector3(0.035f, width * 0.36f, 0.035f), EditorKit.Mat("Door_PushBarGreen", new Color(0.05f, 0.5f, 0.25f), 0.6f), new Vector3(0f, 0f, 90f));
                EditorKit.Part("CaseL", PrimitiveType.Cube, leaf.transform, new Vector3(-width * 0.38f, -height * 0.5f + 1.0f, -t * 0.5f - 0.03f), new Vector3(0.06f, 0.08f, 0.06f), steel);
                EditorKit.Part("CaseR", PrimitiveType.Cube, leaf.transform, new Vector3(width * 0.38f, -height * 0.5f + 1.0f, -t * 0.5f - 0.03f), new Vector3(0.06f, 0.08f, 0.06f), steel);
                TextKit.Label(leaf.transform, "PushText", "POUSSER • PUSH • " + ArabicShaper.Shape("ادفع"), new Vector3(0f, -height * 0.5f + 1.12f, -t * 0.5f - 0.001f), Vector3.zero, 0.02f, new Color(0.05f, 0.4f, 0.2f), 0.6f, 0.04f);
            }
            else
            {
                handle = EditorKit.Pivot("Handle", leaf.transform, new Vector3(width * 0.42f, -height * 0.5f + 1.02f, 0f));
                foreach (float side in new[] { -1f, 1f })
                {
                    EditorKit.Part("Rose" + side, PrimitiveType.Cylinder, handle, new Vector3(0f, 0f, side * (t * 0.5f + 0.005f)), new Vector3(0.05f, 0.005f, 0.05f), steel, new Vector3(90f, 0f, 0f));
                    EditorKit.Part("Lever" + side, PrimitiveType.Cylinder, handle, new Vector3(-0.055f, 0f, side * (t * 0.5f + 0.04f)), new Vector3(0.02f, 0.06f, 0.02f), steel, new Vector3(0f, 0f, 90f));
                    EditorKit.Part("Neck" + side, PrimitiveType.Cylinder, handle, new Vector3(0f, 0f, side * (t * 0.5f + 0.022f)), new Vector3(0.018f, 0.02f, 0.018f), steel, new Vector3(90f, 0f, 0f));
                }
            }
            foreach (float side in new[] { -1f, 1f })
                EditorKit.Part("KickPlate" + side, PrimitiveType.Cube, leaf.transform, new Vector3(0f, -height * 0.5f + 0.13f, side * (t * 0.5f + 0.001f)), new Vector3(width - 0.06f, 0.24f, 0.002f), steel);
            if (fireDoor)
            {
                // Overhead closer + "keep shut" mandatory sign (blue disc).
                EditorKit.Part("CloserBody", PrimitiveType.Cube, root.transform, new Vector3(width * 0.3f, height - 0.06f, -0.1f), new Vector3(0.3f, 0.06f, 0.06f), EditorKit.Mat("Door_CloserSilver", new Color(0.7f, 0.7f, 0.72f), 0.6f, 0.8f));
                EditorKit.Part("CloserArm", PrimitiveType.Cube, hinge, new Vector3(width * 0.35f, height - 0.05f, -0.07f), new Vector3(0.3f, 0.015f, 0.02f), steel);
                var disc = EditorKit.Part("KeepShutDisc", PrimitiveType.Cylinder, leaf.transform, new Vector3(0f, 0.45f, -t * 0.5f - 0.002f), new Vector3(0.24f, 0.001f, 0.24f),
                    EditorKit.Mat("Door_SignBlue", new Color(0.0f, 0.32f, 0.62f), 0.3f), new Vector3(90f, 0f, 0f), false, false);
                TextKit.Label(leaf.transform, "KeepShut", "PORTE COUPE-FEU\nMAINTENIR FERMÉE\nFIRE DOOR KEEP SHUT", new Vector3(0f, 0.45f, -t * 0.5f - 0.004f), Vector3.zero, 0.013f, Color.white, 0.2f, 0.12f);
                TextKit.Label(leaf.transform, "KeepShutB", "FIRE DOOR\nKEEP SHUT\n" + ArabicShaper.Shape("باب مقاوم للحريق"), new Vector3(0f, 0.45f, t * 0.5f + 0.004f), new Vector3(0f, 180f, 0f), 0.013f, Color.white, 0.2f, 0.12f);
                EditorKit.Part("KeepShutDiscB", PrimitiveType.Cylinder, leaf.transform, new Vector3(0f, 0.45f, t * 0.5f + 0.002f), new Vector3(0.24f, 0.001f, 0.24f),
                    EditorKit.Mat("Door_SignBlue", new Color(0.0f, 0.32f, 0.62f), 0.3f), new Vector3(90f, 0f, 0f), false, false);
            }
            var link = root.AddComponent<FireDoorLink>();
            link.roomA = a; link.roomB = b; link.width = width; link.headHeight = height - 0.05f;
            link.hinge = hinge; link.closedYaw = 0f; link.isFireDoor = fireDoor;
            link.startOpen = Mathf.Clamp01(Mathf.Abs(startOpenDeg) / 90f);
            var src = leaf.AddComponent<AudioSource>(); src.playOnAwake = false; src.spatialBlend = 1f;
            var door = leaf.AddComponent<FireDoor>();
            EditorKit.Wire(door, "definition", EquipmentBuilder.Def("door"));
            EditorKit.SetBool(door, "grabbable", false);
            EditorKit.Wire(door, "link", link);
            EditorKit.Wire(door, "hinge", hinge);
            EditorKit.Wire(door, "handle", handle);
            EditorKit.Wire(door, "audioSource", src);
            EditorKit.Wire(door, "openClip", AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/Imported/Kenney/ImpactSounds/Audio/impactWood_light_000.ogg"));
            EditorKit.Wire(door, "closeClip", AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/Imported/Kenney/ImpactSounds/Audio/impactWood_heavy_000.ogg"));
            EditorKit.WireArray(door, "heatRenderers", heat.ToArray());
            EditorKit.SetFloat(door, "openAngle", 95f);
            leaf.AddComponent<XRSimpleInteractable>();
            leaf.AddComponent<XRInteractableBridge>();
            SetLayer(leaf, "Interactable");
            return link;
        }

        public static void SetLayer(GameObject go, string layer)
        {
            int l = LayerMask.NameToLayer(layer);
            if (l >= 0) EditorKit.SetLayerRecursive(go, l);
        }
    }
}
