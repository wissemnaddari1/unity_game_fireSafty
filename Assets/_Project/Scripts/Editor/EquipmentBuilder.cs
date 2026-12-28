using System.Collections.Generic;
using System.Linq;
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
    /// Tools > Equipment > Build Equipment (FS-T1). Builds the equipment definitions and prefabs:
    /// water / foam / CO2 / powder extinguishers and a hose reel (Poly Haven extinguisher body, cleaned
    /// of its stand, foreign label and baked hose; plus interactive pin, hose, nozzle/horn, gauge, colour
    /// band, FR/EN/AR label), wall brackets, fire blanket in pull-tab case, first-aid kit (Poly Haven
    /// medical box, opening lid), gloves. Facilities (call point, isolator, valve, signs, doors) are in FacilityKit.
    /// </summary>
    public static class EquipmentBuilder
    {
        public const string PrefabDir = "Assets/_Project/Prefabs/Equipment";
        public const string DataDir = "Assets/_Project/Data/Equipment";
        const string PH = EditorUtil.ImportedRoot + "/PolyHaven/Models/";
        const string KenneySfx = "Assets/_Project/Audio/Imported/Kenney/ImpactSounds/Audio/";

        public static Material Outline;

        [MenuItem("Tools/Equipment/Build Equipment", priority = 10)]
        public static void BuildAll()
        {
            EditorKit.EnsureFolder(PrefabDir);
            EditorKit.EnsureFolder(DataDir);
            BuildOutlineMaterial();
            var defs = BuildDefinitions();
            var fx = JetMaterials();
            BuildExtinguisher(defs["water"], "EXT_Water", false, fx);
            BuildExtinguisher(defs["foam"], "EXT_Foam", false, fx);
            BuildExtinguisher(defs["co2"], "EXT_CO2", true, fx);
            BuildExtinguisher(defs["powder"], "EXT_Powder", false, fx);
            BuildHoseReel(defs["hose"], fx);
            BuildBracket();
            BuildBlanketStation(defs["blanket"]);
            BuildFirstAidKit(defs["kit"]);
            BuildGloves(defs["gloves"]);
            BuildAed(defs["aed"]);
            FacilityKit.BuildPrefabs(defs);
            AssetDatabase.SaveAssets();
            Debug.Log("[Equipment] Definitions + prefabs built in " + PrefabDir);
        }

        public static GameObject Prefab(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/" + name + ".prefab");
        public static EquipmentDefinition Def(string id) => AssetDatabase.LoadAssetAtPath<EquipmentDefinition>(DataDir + "/Equip_" + id + ".asset");

        // ------------------------------------------------------------------ data

        static Dictionary<string, EquipmentDefinition> BuildDefinitions()
        {
            var d = new Dictionary<string, EquipmentDefinition>();
            EquipmentDefinition Make(string id, EquipmentKind kind, string en, string fr, string ar, string code,
                string tipEn, string tipFr, string tipAr)
            {
                string path = DataDir + "/Equip_" + id + ".asset";
                var def = AssetDatabase.LoadAssetAtPath<EquipmentDefinition>(path);
                if (def == null) { def = ScriptableObject.CreateInstance<EquipmentDefinition>(); AssetDatabase.CreateAsset(def, path); }
                def.id = id; def.kind = kind; def.displayName = en; def.displayNameFR = fr; def.displayNameAR = ar; def.logCode = code;
                def.tooltip = tipEn; def.tooltipFR = tipFr; def.tooltipAR = tipAr;
                EditorUtility.SetDirty(def);
                d[id] = def;
                return def;
            }
            var w = Make("water", EquipmentKind.Extinguisher, "Water extinguisher 6 L", "Extincteur eau pulvérisée 6 L", "مطفأة ماء 6 لتر", "EQUIP_EXT_WATER",
                "Class A (paper, wood, fabric). NEVER on oil, fat or live electrics. Pull pin, aim at the base, squeeze, sweep.",
                "Classe A (papier, bois, tissu). JAMAIS sur l'huile ou l'électricité sous tension. Goupille, viser la base, presser, balayer.",
                "للفئة أ (ورق، خشب، قماش). لا تستعمل أبدا على الزيت أو الكهرباء. اسحب المسمار، صوّب نحو القاعدة، اضغط، حرّك يمينا ويسارا.");
            w.agent = ExtinguishingAgent.Water; w.charge = 6f; w.dischargeSeconds = 40f; w.range = 4f; w.coneHalfAngle = 7f; w.minSafeDistance = 1.5f; w.pressureBar = 15f; w.classesLabel = "A"; w.bandColor = new Color(0.95f, 0.95f, 0.95f);
            var f = Make("foam", EquipmentKind.Extinguisher, "Foam extinguisher 6 L", "Extincteur mousse 6 L", "مطفأة رغوة 6 لتر", "EQUIP_EXT_FOAM",
                "Classes A and B (flammable liquids). Not for cooking oil or live electrics.",
                "Classes A et B (liquides inflammables). Pas sur l'huile de cuisson ni l'électricité sous tension.",
                "للفئتين أ و ب (السوائل القابلة للاشتعال). لا تستعمل على زيت الطبخ أو الكهرباء.");
            f.agent = ExtinguishingAgent.Foam; f.charge = 6f; f.dischargeSeconds = 35f; f.range = 3.5f; f.coneHalfAngle = 8f; f.minSafeDistance = 1.5f; f.pressureBar = 15f; f.classesLabel = "AB"; f.bandColor = new Color(0.95f, 0.85f, 0.55f);
            var c = Make("co2", EquipmentKind.Extinguisher, "CO2 extinguisher 2 kg", "Extincteur CO2 2 kg", "مطفأة ثاني أكسيد الكربون 2 كغ", "EQUIP_EXT_CO2",
                "Electrical equipment and class B. Horn gets very cold: hold the handle only. Weak on paper/wood (re-ignition).",
                "Matériel électrique et classe B. Le diffuseur devient glacé : tenir par la poignée. Peu efficace sur papier/bois (reprise).",
                "للأجهزة الكهربائية والفئة ب. البوق يصبح باردا جدا: أمسك المقبض فقط. ضعيفة على الورق والخشب.");
            c.agent = ExtinguishingAgent.CO2; c.charge = 2f; c.dischargeSeconds = 12f; c.range = 2.5f; c.coneHalfAngle = 12f; c.minSafeDistance = 1f; c.pressureBar = 0f; c.classesLabel = "BC"; c.bandColor = new Color(0.08f, 0.08f, 0.08f);
            var p = Make("powder", EquipmentKind.Extinguisher, "ABC powder extinguisher 6 kg", "Extincteur poudre ABC 6 kg", "مطفأة مسحوق 6 كغ", "EQUIP_EXT_POWDER",
                "Classes A, B, C (gas) and electrical. Dense cloud: reduces visibility; do not use in small closed rooms.",
                "Classes A, B, C (gaz) et électrique. Nuage dense : réduit la visibilité ; éviter en petit local fermé.",
                "للفئات أ، ب، ج والكهرباء. سحابة كثيفة تقلل الرؤية.");
            p.agent = ExtinguishingAgent.DryPowder; p.charge = 6f; p.dischargeSeconds = 15f; p.range = 4.5f; p.coneHalfAngle = 11f; p.minSafeDistance = 1.5f; p.pressureBar = 15f; p.classesLabel = "ABC"; p.bandColor = new Color(0.1f, 0.35f, 0.75f);
            var h = Make("hose", EquipmentKind.HoseReel, "Fire hose reel (RIA)", "Robinet d'incendie armé (RIA)", "بكرة خرطوم الحريق", "EQUIP_EXT_HOSE",
                "Water only (class A). Open the valve, unroll, aim at the base. Never on electrics or oil.",
                "Eau uniquement (classe A). Ouvrir la vanne, dérouler, viser la base. Jamais sur l'électricité ou l'huile.",
                "ماء فقط (الفئة أ). لا تستعمل على الكهرباء أو الزيت.");
            h.agent = ExtinguishingAgent.Water; h.charge = 999f; h.unlimited = true; h.dischargeSeconds = 999f; h.range = 6f; h.coneHalfAngle = 6f; h.minSafeDistance = 2f; h.pressureBar = 6f; h.classesLabel = "A"; h.bandColor = Color.white;
            Make("blanket", EquipmentKind.FireBlanket, "Fire blanket", "Couverture anti-feu", "بطانية الحريق", "EQUIP_BLANKET",
                "Pull both tabs down. Hold it up to protect your hands, lay it over the pan / person, turn off the heat, leave it 30 min.",
                "Tirer les deux languettes. Se protéger les mains, poser sur la poêle / la personne, couper le feu, laisser 30 min.",
                "اسحب الشريطين. احم يديك، ضعها فوق المقلاة أو الشخص، أطفئ مصدر الحرارة، اتركها 30 دقيقة.");
            Make("callpoint", EquipmentKind.CallPoint, "Manual call point", "Déclencheur manuel d'alarme", "زر إنذار الحريق اليدوي", "EQUIP_CALLPOINT",
                "Push the glass to raise the alarm for the whole building.",
                "Appuyer sur la vitre pour déclencher l'alarme de tout le bâtiment.",
                "اضغط على الزجاج لإطلاق إنذار المبنى بالكامل.");
            Make("door", EquipmentKind.FireDoor, "Fire door", "Porte coupe-feu", "باب مقاوم للحريق", "EQUIP_DOOR",
                "Feel the door and handle with the BACK of your hand before opening. Hot = do not open. Close doors behind you.",
                "Tâter la porte et la poignée avec le DOS de la main avant d'ouvrir. Chaude = ne pas ouvrir. Refermer derrière soi.",
                "المس الباب والمقبض بظهر اليد قبل الفتح. ساخن = لا تفتح. أغلق الأبواب خلفك.");
            Make("isolator", EquipmentKind.PowerIsolator, "Main power isolator", "Coupure générale électrique", "القاطع الكهربائي الرئيسي", "EQUIP_ISOLATOR",
                "Cut the power before fighting an electrical fire.",
                "Couper le courant avant d'attaquer un feu électrique.",
                "اقطع الكهرباء قبل مكافحة حريق كهربائي.");
            Make("gasvalve", EquipmentKind.GasValve, "Gas isolation valve", "Vanne de coupure gaz", "صمام قطع الغاز", "EQUIP_GASVALVE",
                "Quarter turn: handle across the pipe = closed. Close the gas before anything else.",
                "Quart de tour : poignée en travers du tuyau = fermé. Couper le gaz avant tout.",
                "ربع دورة: المقبض عرضي = مغلق. أغلق الغاز أولا.");
            Make("kit", EquipmentKind.FirstAidKit, "First-aid kit", "Trousse de secours", "حقيبة الإسعافات الأولية", "EQUIP_KIT",
                "Open (Q / other hand). Gloves first, then sterile dressings, burn gel, foil blanket.",
                "Ouvrir (Q / autre main). Gants d'abord, puis compresses stériles, gel brûlure, couverture de survie.",
                "افتحها. القفازات أولا، ثم الضمادات المعقمة وجل الحروق والبطانية الحرارية.");
            Make("gloves", EquipmentKind.Gloves, "Disposable gloves", "Gants à usage unique", "قفازات طبية", "EQUIP_GLOVES",
                "Use (trigger / click) to put them on before touching a victim.",
                "Utiliser (gâchette / clic) pour les enfiler avant de toucher une victime.",
                "استعملها قبل لمس المصاب.");
            Make("aed", EquipmentKind.AED, "Defibrillator (AED)", "Défibrillateur (DAE)", "جهاز إزالة الرجفان", "EQUIP_AED",
                "Open, follow the voice: pads on bare chest, nobody touches during analysis, press the flashing button if told.",
                "Ouvrir et suivre la voix : électrodes sur thorax nu, personne ne touche pendant l'analyse, choc si demandé.",
                "افتح واتبع التعليمات الصوتية: الأقطاب على الصدر، لا أحد يلمس أثناء التحليل.");
            return d;
        }

        // ------------------------------------------------------------------ materials

        static void BuildOutlineMaterial()
        {
            EditorKit.EnsureFolder("Assets/_Project/Resources");
            string path = "Assets/_Project/Resources/OutlineMaterial.mat";
            var shader = Shader.Find("Project/Outline");
            if (shader == null) { Debug.LogWarning("[Equipment] Outline shader missing"); return; }
            Outline = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (Outline == null) { Outline = new Material(shader) { name = "OutlineMaterial" }; AssetDatabase.CreateAsset(Outline, path); }
            Outline.shader = shader;
            Outline.enableInstancing = true;
            EditorUtility.SetDirty(Outline);
        }

        public static Material TexMat(string name, Texture2D tex, float smoothness = 0.35f, Color? emission = null, float metallic = 0f)
        {
            var m = EditorKit.Mat(name, Color.white, smoothness, metallic, emission);
            m.SetTexture("_BaseMap", tex);
            if (emission.HasValue)
            {
                m.SetTexture("_EmissionMap", tex);
                m.EnableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        struct JetFx { public Material water, foam, co2, powder, steam; }

        static JetFx JetMaterials()
        {
            var smoke = AssetDatabase.LoadAssetAtPath<Texture2D>(ProceduralMedia.TextureDir + "/T_SmokePuff.png");
            return new JetFx
            {
                water = FireAssetsBuilder.ParticleMat("FX_Jet_Water", smoke, false, true, new Color(0.78f, 0.88f, 1f, 0.55f)),
                foam = FireAssetsBuilder.ParticleMat("FX_Jet_Foam", smoke, false, true, new Color(1f, 1f, 0.97f, 0.85f)),
                co2 = FireAssetsBuilder.ParticleMat("FX_Jet_CO2", smoke, false, true, new Color(0.95f, 0.97f, 1f, 0.7f)),
                powder = FireAssetsBuilder.ParticleMat("FX_Jet_Powder", smoke, false, true, new Color(0.98f, 0.96f, 0.88f, 0.85f)),
                steam = FireAssetsBuilder.ParticleMat("FX_Steam", smoke, false, true, new Color(0.92f, 0.94f, 0.96f, 0.6f)),
            };
        }

        // ------------------------------------------------------------------ extinguisher body (Poly Haven, cleaned)

        struct ExtBody
        {
            public Mesh mesh;
            public Material[] mats;
            public float radius, height;
            public Vector3 gauge, gaugeNormal, hoseTop;
        }

        static readonly Dictionary<bool, ExtBody> s_Body = new Dictionary<bool, ExtBody>();

        /// <summary>
        /// Slices the Poly Haven model: removes the display stand, the Korean label (paper submesh) and the
        /// baked hose (everything outside the cylinder below the valve head), re-centres it on its axis,
        /// rotates the gauge to the front (+Z) and puts the base on y = 0. CO2 variant drops the gauge glass.
        /// </summary>
        static ExtBody CleanBody(bool co2)
        {
            if (s_Body.TryGetValue(co2, out var cached) && cached.mesh != null) return cached;
            // (the stand's bottom slice no longer defines the axis: it is offset from the cylinder)
            var body = new ExtBody();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(PH + "korean_fire_extinguisher_01/korean_fire_extinguisher_01.fbx");
            var mf = model != null ? model.GetComponentInChildren<MeshFilter>() : null;
            if (mf == null) { Debug.LogWarning("[Equipment] Poly Haven extinguisher missing: lathe fallback."); return LatheBody(co2); }
            var src = mf.sharedMesh;
            var mr = mf.GetComponent<MeshRenderer>();
            // Full model matrix (the FBX root carries a 0.01 unit scale): measurements below are in metres.
            Matrix4x4 toRoot = mf.transform.localToWorldMatrix; // as instantiated (root carries the axis conversion)
            var v = src.vertices;
            var nrm = src.normals;
            for (int i = 0; i < v.Length; i++) { v[i] = toRoot.MultiplyPoint3x4(v[i]); if (nrm.Length == v.Length) nrm[i] = toRoot.MultiplyVector(nrm[i]).normalized; }

            float minY = float.MaxValue, maxY = float.MinValue;
            foreach (var p in v) { minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y); }
            // Normalise to real size (unit scale of the FBX varies): the whole unit incl. stand is ~0.62 m.
            float k = 0.62f / Mathf.Max(1e-6f, maxY - minY);
            for (int i = 0; i < v.Length; i++) v[i] *= k;
            minY *= k; maxY *= k;
            float H = maxY - minY;
            // Submesh roles by material name.
            var mats = mr.sharedMaterials;
            Debug.Log("[Equipment] extinguisher submeshes: " + src.subMeshCount + " materials: " + string.Join(", ", mats.Select(m => m != null ? m.name : "null")));
            int paper = -1, glass = -1;
            for (int i = 0; i < mats.Length; i++)
            {
                string n = mats[i] != null ? mats[i].name.ToLowerInvariant() : "";
                if (n.Contains("paper")) paper = i;
                else if (n.Contains("glass")) glass = i;
            }
            // Axis + radius: scan 3 cm height slabs and keep the one whose X and Z extents match (a clean
            // cylinder ring: no hose, no stand, no strap). Its extents give the axis and the radius.
            Vector2 axis = Vector2.zero;
            float R = 0.075f;
            var rings = new List<(float d, Vector2 c)>();
            for (float y0 = minY + 0.1f * H; y0 < minY + 0.75f * H; y0 += 0.01f)
            {
                float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue; int cnt = 0;
                foreach (var p in v)
                {
                    if (p.y < y0 || p.y >= y0 + 0.01f) continue;
                    cnt++; x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.z); z1 = Mathf.Max(z1, p.z);
                }
                float dx = x1 - x0, dz = z1 - z0;
                if (cnt < 16 || dx < 0.08f || Mathf.Abs(dx - dz) > 0.04f * Mathf.Max(dx, dz)) continue;
                rings.Add(((dx + dz) * 0.5f, new Vector2((x0 + x1) * 0.5f, (z0 + z1) * 0.5f)));
            }
            if (rings.Count > 0)
            {
                // The cylinder contributes most clean rings: take the median diameter (stand rim / shoulder are outliers).
                rings.Sort((p, q) => p.d.CompareTo(q.d));
                var med = rings[rings.Count / 2];
                axis = med.c;
                R = med.d * 0.5f;
                Debug.Log($"[Equipment] cylinder rings={rings.Count} median d={med.d:F3}");
            }
            float Rad(Vector3 p) => new Vector2(p.x - axis.x, p.z - axis.y).magnitude;

            // Gauge = glass submesh bounds.
            Vector3 gauge = new Vector3(axis.x, minY + 0.85f * H, axis.y + R);
            if (glass >= 0)
            {
                var gt = src.GetTriangles(glass);
                if (gt.Length > 0)
                {
                    var b = new Bounds(v[gt[0]], Vector3.zero);
                    foreach (int idx in gt) b.Encapsulate(v[idx]);
                    gauge = b.center;
                }
            }
            float headY = Mathf.Min(gauge.y - 0.04f * H, minY + 0.8f * H);
            // Stand top: highest vertex well outside the cylinder in the lower third.
            float standTop = minY;
            foreach (var p in v) if (p.y < minY + 0.3f * H && Rad(p) > R * 1.25f && Mathf.Abs(p.x - axis.x) > R * 1.2f) standTop = Mathf.Max(standTop, p.y);

            // Hose attach (highest removed point outside the cylinder below the head).
            Vector3 hoseTop = new Vector3(axis.x - R, headY, axis.y);
            float hoseBest = float.MinValue;
            foreach (var p in v)
                if (p.y < headY && p.y > standTop + 0.05f * H && Rad(p) > R * 1.15f && p.y > hoseBest) { hoseBest = p.y; hoseTop = p; }

            var keep = new List<int>();
            for (int i = 0; i < src.subMeshCount; i++)
            {
                if (i == paper) continue;
                if (co2 && i == glass) continue;
                keep.Add(i);
            }
            var tmp = new Mesh { indexFormat = src.indexFormat };
            tmp.vertices = v;
            tmp.normals = nrm;
            tmp.tangents = src.tangents;
            tmp.uv = src.uv;
            tmp.subMeshCount = src.subMeshCount;
            for (int i = 0; i < src.subMeshCount; i++) tmp.SetTriangles(src.GetTriangles(i), i);
            var sliced = ProcMesh.Slice(tmp, (p0, p1, p2, sm) =>
            {
                Vector3 cen = (p0 + p1 + p2) / 3f;
                float rMax = Mathf.Max(Rad(p0), Mathf.Max(Rad(p1), Rad(p2)));
                if (cen.y < standTop + 0.03f && Rad(cen) > R * 1.02f) return false;  // stand (and its top ring)
                if (cen.y > standTop - 0.01f && cen.y < headY && rMax > R * 1.04f) return false; // baked hose, strap buckle
                return true;
            }, keep.ToArray());
            Object.DestroyImmediate(tmp);

            // Re-centre, rotate gauge to +Z, base at y = 0.
            var sv = sliced.vertices;
            var sn = sliced.normals;
            float lowY = float.MaxValue;
            for (int sm = 0; sm < sliced.subMeshCount; sm++)
                foreach (int idx in sliced.GetTriangles(sm)) lowY = Mathf.Min(lowY, sv[idx].y);
            float yaw = Mathf.Atan2(gauge.x - axis.x, gauge.z - axis.y) * Mathf.Rad2Deg;
            var rot = Quaternion.Euler(0f, -yaw, 0f);
            Vector3 Xf(Vector3 p) => rot * new Vector3(p.x - axis.x, p.y - lowY, p.z - axis.y);
            for (int i = 0; i < sv.Length; i++) { sv[i] = Xf(sv[i]); if (sn != null && sn.Length == sv.Length) sn[i] = rot * sn[i]; }
            sliced.vertices = sv;
            if (sn != null && sn.Length == sv.Length) sliced.normals = sn;
            sliced.RecalculateBounds();
            sliced.RecalculateTangents();

            body.mesh = ProcMesh.Save(sliced, co2 ? "M_ExtBody_CO2" : "M_ExtBody");
            var matsKept = new Material[keep.Count];
            for (int i = 0; i < keep.Count; i++) matsKept[i] = mats[keep[i]];
            body.mats = matsKept;
            body.radius = R;
            body.height = maxY - lowY;
            body.gauge = Xf(gauge);
            body.gaugeNormal = Vector3.forward;
            body.hoseTop = Xf(hoseTop);
            body.hoseTop.y = Mathf.Max(body.hoseTop.y, body.height * 0.7f);
            s_Body[co2] = body;
            Debug.Log($"[Equipment] Extinguisher body cleaned: H={body.height:F3} R={R:F3} standTop={standTop - minY:F3} head={headY - minY:F3} gauge={body.gauge}");
            return body;
        }

        /// <summary>Fallback when the Poly Haven model is absent: lathed body + head.</summary>
        static ExtBody LatheBody(bool co2)
        {
            float R = co2 ? 0.065f : 0.08f, H = 0.56f;
            var prof = new[]
            {
                new Vector2(R * 0.85f, 0f), new Vector2(R, 0.01f), new Vector2(R, H * 0.72f), new Vector2(R * 0.9f, H * 0.8f),
                new Vector2(R * 0.55f, H * 0.86f), new Vector2(0.022f, H * 0.88f), new Vector2(0.022f, H * 0.95f), new Vector2(0f, H * 0.95f)
            };
            var red = EditorKit.Mat("Ext_RedPaint", new Color(0.72f, 0.05f, 0.04f), 0.75f, 0.2f);
            return new ExtBody
            {
                mesh = ProcMesh.Save(ProcMesh.Lathe(prof, 36), co2 ? "M_ExtBodyLathe_CO2" : "M_ExtBodyLathe"),
                mats = new[] { red }, radius = R, height = H,
                gauge = new Vector3(0f, H * 0.86f, R * 0.6f), gaugeNormal = Vector3.forward, hoseTop = new Vector3(-0.03f, H * 0.87f, 0f)
            };
        }

        // ------------------------------------------------------------------ extinguishers

        /// <summary>Shaped Arabic; a long name is broken after its first word (left to wrap, visual-order text puts its lines in the wrong order).</summary>
        static string TwoLines(string ar)
        {
            int cut = ar.Length > 24 ? ar.IndexOf(' ') : -1;
            return cut < 0 ? ArabicShaper.Shape(ar) : ArabicShaper.Shape(ar.Substring(0, cut)) + "\n" + ArabicShaper.Shape(ar.Substring(cut + 1));
        }

        static GameObject BuildExtinguisher(EquipmentDefinition def, string prefabName, bool co2, JetFx fx)
        {
            var b = CleanBody(co2);
            float targetH = co2 ? 0.6f : 0.58f;
            float s = targetH / Mathf.Max(0.1f, b.height);
            float R = b.radius * s, H = targetH;

            var root = new GameObject(prefabName);
            try
            {
                int layer = LayerMask.NameToLayer("Interactable");
                var bodyGo = new GameObject("Body");
                bodyGo.transform.SetParent(root.transform, false);
                bodyGo.transform.localScale = Vector3.one * s;
                bodyGo.AddComponent<MeshFilter>().sharedMesh = b.mesh;
                bodyGo.AddComponent<MeshRenderer>().sharedMaterials = b.mats;

                // Colour band (EN 3: 5 % colour zone identifying the agent).
                var bandMesh = ProcMesh.Save(ProcMesh.Lathe(new[] { new Vector2(1f, 0f), new Vector2(1f, 1f) }, 40, false, false), "M_ExtBand");
                var band = new GameObject("AgentBand");
                band.transform.SetParent(root.transform, false);
                band.transform.localPosition = new Vector3(0f, H * 0.66f, 0f);
                band.transform.localScale = new Vector3(R * 1.012f, H * 0.055f, R * 1.012f);
                band.AddComponent<MeshFilter>().sharedMesh = bandMesh;
                band.AddComponent<MeshRenderer>().sharedMaterial = EditorKit.Mat("Ext_Band_" + def.id, def.bandColor, 0.6f, 0.1f);

                // Label (curved) with pictograms + FR/EN/AR text.
                var labelTex = SignArt.ExtinguisherLabel(def.id, def.bandColor, def.classesLabel);
                var labelMesh = ProcMesh.Save(ProcMesh.CylinderPatch(1f, 1f, 130f, 24), "M_ExtLabel");
                var label = new GameObject("Label");
                label.transform.SetParent(root.transform, false);
                label.transform.localPosition = new Vector3(0f, H * 0.42f, 0f);
                label.transform.localScale = new Vector3(R * 1.008f, H * 0.46f, R * 1.008f);
                label.AddComponent<MeshFilter>().sharedMesh = labelMesh;
                var lr = label.AddComponent<MeshRenderer>();
                lr.sharedMaterial = TexMat("Ext_Label_" + def.id, labelTex, 0.25f);
                lr.shadowCastingMode = ShadowCastingMode.Off;
                string agentTitle = def.agent == ExtinguishingAgent.CO2 ? "CO2" :
                    def.agent == ExtinguishingAgent.DryPowder ? "POUDRE ABC" :
                    def.agent == ExtinguishingAgent.Foam ? "MOUSSE" : "EAU + ADDITIF";
                var t1 = TextKit.Label(root.transform, "LabelTitle", agentTitle, new Vector3(0f, H * 0.52f, R * 1.03f), new Vector3(0f, 180f, 0f), 0.022f, new Color(0.1f, 0.1f, 0.1f), R * 1.4f, 0.04f);
                t1.fontStyle = TMPro.FontStyles.Bold;
                TextKit.Label(root.transform, "LabelSub", def.displayName + "\n" + TwoLines(def.displayNameAR), new Vector3(0f, H * 0.44f, R * 1.03f), new Vector3(0f, 180f, 0f), 0.011f, new Color(0.15f, 0.15f, 0.15f), R * 1.5f, 0.05f, false);
                TextKit.Label(root.transform, "LabelClasses", string.Join("   ", def.classesLabel.ToCharArray().Select(ch => ch.ToString())), new Vector3(-R * 0.08f, H * 0.29f, R * 1.03f), new Vector3(0f, 180f, 0f), 0.02f, Color.white, R * 1.6f, 0.03f);

                // Gauge (not on CO2).
                Transform needle = null;
                if (!co2)
                {
                    var face = EditorKit.Pivot("GaugeFace", root.transform, b.gauge * s + Vector3.forward * 0.004f);
                    face.localRotation = Quaternion.LookRotation(-Vector3.forward, Vector3.up);
                    var dialMesh = ProcMesh.Save(ProcMesh.Lathe(new[] { new Vector2(0f, 0f), new Vector2(1f, 0f) }, 28, false, false), "M_Disc");
                    var dial = new GameObject("Dial");
                    dial.transform.SetParent(face, false);
                    dial.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                    dial.transform.localScale = Vector3.one * 0.019f;
                    dial.AddComponent<MeshFilter>().sharedMesh = dialMesh;
                    dial.AddComponent<MeshRenderer>().sharedMaterial = TexMat("Ext_GaugeDial", SignArt.GaugeDial(), 0.8f);
                    needle = EditorKit.Pivot("Needle", face, new Vector3(0f, 0f, -0.0015f));
                    EditorKit.Part("NeedleBar", PrimitiveType.Cube, needle, new Vector3(0f, 0.008f, 0f), new Vector3(0.0015f, 0.016f, 0.0008f), EditorKit.Mat("Ext_NeedleRed", new Color(0.8f, 0.05f, 0.05f), 0.5f), null, false, false);
                }

                // Pin, ring and tamper seal at the valve head.
                var black = EditorKit.Mat("Ext_BlackRubber", new Color(0.015f, 0.015f, 0.015f), 0.2f);
                var steel = EditorKit.Mat("Ext_Steel", new Color(0.75f, 0.76f, 0.78f), 0.75f, 0.9f);
                var yellowPin = EditorKit.Mat("Ext_PinYellow", new Color(0.95f, 0.75f, 0.1f), 0.5f, 0.6f);
                float headY = Mathf.Max(b.gauge.y * s + 0.03f, H * 0.88f);
                var pinGo = new GameObject("Pin");
                pinGo.transform.SetParent(root.transform, false);
                pinGo.transform.localPosition = new Vector3(0.012f, headY, 0.0f);
                EditorKit.Part("Rod", PrimitiveType.Cylinder, pinGo.transform, new Vector3(0f, 0f, 0f), new Vector3(0.004f, 0.03f, 0.004f), steel, new Vector3(0f, 0f, 90f));
                var ring = new GameObject("Ring");
                ring.transform.SetParent(pinGo.transform, false);
                ring.transform.localPosition = new Vector3(0.048f, -0.012f, 0f);
                ring.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                ring.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.Torus(0.017f, 0.0028f), "M_PinRing");
                ring.AddComponent<MeshRenderer>().sharedMaterial = yellowPin;
                var pinCol = pinGo.AddComponent<SphereCollider>();
                pinCol.center = new Vector3(0.045f, -0.01f, 0f);
                pinCol.radius = 0.028f;
                var pinIb = pinGo.AddComponent<ExtinguisherPin>();
                EditorKit.SetString(pinIb, "displayName", "Safety pin");
                EditorKit.SetString(pinIb, "guidedTooltip", "Pull the pin (P of PASS).");
                EditorKit.SetString(pinIb, "logCode", "EQUIP_PIN");
                EditorKit.SetBool(pinIb, "snapToBrackets", false);
                var pinXr = pinGo.AddComponent<XRGrabInteractable>();
                pinXr.attachTransform = ring.transform;
                var pinRb = pinGo.GetComponent<Rigidbody>();
                if (pinRb != null) { pinRb.isKinematic = true; pinRb.useGravity = false; }
                pinGo.AddComponent<XRInteractableBridge>();
                var seal = EditorKit.Part("TamperSeal", PrimitiveType.Cube, root.transform, new Vector3(0.03f, headY - 0.008f, 0.012f), new Vector3(0.012f, 0.006f, 0.004f), EditorKit.Mat("Ext_SealGreen", new Color(0.1f, 0.7f, 0.25f), 0.4f));

                // Hose + nozzle (or CO2 horn).
                var hoseRoot = EditorKit.Pivot("HoseRoot", root.transform, b.hoseTop * s);
                hoseRoot.localRotation = Quaternion.LookRotation(new Vector3(b.hoseTop.x > 0.005f ? 1f : -1f, -0.6f, 0f), Vector3.up);
                float hoseSide = b.hoseTop.x > 0.005f ? 1f : -1f; // hang the nozzle on the same side as the hose outlet
                var nozzlePivot = EditorKit.Pivot("NozzlePivot", root.transform, new Vector3(hoseSide * (R + 0.03f), H * (co2 ? 0.42f : 0.3f), 0.0f));
                nozzlePivot.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
                Transform nozzle;
                if (co2)
                {
                    var horn = new GameObject("Horn");
                    horn.transform.SetParent(nozzlePivot, false);
                    horn.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    horn.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.Lathe(new[]
                    {
                        new Vector2(0.012f, 0f), new Vector2(0.014f, 0.03f), new Vector2(0.03f, 0.12f), new Vector2(0.055f, 0.22f), new Vector2(0.052f, 0.225f)
                    }, 24, true, false), "M_CO2Horn");
                    horn.AddComponent<MeshRenderer>().sharedMaterial = black;
                    EditorKit.Part("HornGrip", PrimitiveType.Cylinder, nozzlePivot, new Vector3(0f, 0f, 0.015f), new Vector3(0.024f, 0.025f, 0.024f), steel, new Vector3(90f, 0f, 0f));
                    nozzle = EditorKit.Pivot("Nozzle", nozzlePivot, new Vector3(0f, 0f, 0.23f));
                }
                else
                {
                    var nz = new GameObject("NozzleTip");
                    nz.transform.SetParent(nozzlePivot, false);
                    nz.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    nz.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.Lathe(new[]
                    {
                        new Vector2(0.011f, 0f), new Vector2(0.012f, 0.04f), new Vector2(0.009f, 0.075f), new Vector2(0.006f, 0.085f)
                    }, 18, true, true), "M_Nozzle");
                    nz.AddComponent<MeshRenderer>().sharedMaterial = black;
                    nozzle = EditorKit.Pivot("Nozzle", nozzlePivot, new Vector3(0f, 0f, 0.09f));
                }
                var hoseLine = hoseRoot.gameObject.AddComponent<LineRenderer>();
                hoseLine.useWorldSpace = false;
                hoseLine.widthMultiplier = co2 ? 0.026f : 0.02f;
                hoseLine.numCapVertices = 3;
                hoseLine.numCornerVertices = 3;
                hoseLine.sharedMaterial = black;
                hoseLine.shadowCastingMode = ShadowCastingMode.On;
                hoseLine.alignment = LineAlignment.View;
                var aimPose = EditorKit.Pivot("AimPose", root.transform, new Vector3(0.05f, H * 0.55f, R + 0.32f));
                aimPose.localRotation = Quaternion.LookRotation(new Vector3(0f, -0.18f, 1f), Vector3.up);

                // FX
                var jetMat = def.agent == ExtinguishingAgent.CO2 ? fx.co2 : def.agent == ExtinguishingAgent.DryPowder ? fx.powder : def.agent == ExtinguishingAgent.Foam ? fx.foam : fx.water;
                var jet = MakeJet(nozzle, jetMat, def);
                var impact = FireAssetsBuilder.MakePS("Impact", root.transform, def.agent == ExtinguishingAgent.DryPowder ? fx.powder : fx.steam);
                ConfigureImpact(impact, def.agent);

                var hiss = root.AddComponent<AudioSource>();
                hiss.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(ProceduralMedia.AudioDir + "/SFX_Extinguisher_Hiss_Loop.wav");
                hiss.loop = true; hiss.playOnAwake = false; hiss.spatialBlend = 1f; hiss.minDistance = 1f; hiss.maxDistance = 20f;
                var oneShot = nozzle.gameObject.AddComponent<AudioSource>();
                oneShot.playOnAwake = false; oneShot.spatialBlend = 1f;

                // Physics + grab.
                var rb = root.AddComponent<Rigidbody>();
                rb.mass = co2 ? 6f : 9f;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                var capsule = root.AddComponent<CapsuleCollider>();
                capsule.radius = R; capsule.height = H * 0.86f; capsule.center = new Vector3(0f, H * 0.43f, 0f);
                var head = root.AddComponent<BoxCollider>();
                head.center = new Vector3(0f, H * 0.93f, 0f); head.size = new Vector3(R * 1.6f, H * 0.14f, R * 1.2f);
                var grip = EditorKit.Pivot("GripPoint", root.transform, new Vector3(0f, H * 0.97f, -0.01f));
                grip.gameObject.AddComponent<HandPoseHint>().offHandTarget = nozzlePivot;
                var mount = EditorKit.Pivot("Mount", root.transform, new Vector3(0f, H * 0.62f, -R));

                var ext = root.AddComponent<Extinguisher>();
                EditorKit.Wire(ext, "definition", def);
                EditorKit.Wire(ext, "gripPoint", grip);
                EditorKit.Wire(ext, "pin", pinIb);
                EditorKit.Wire(ext, "tamperSeal", seal);
                EditorKit.Wire(ext, "nozzlePivot", nozzlePivot);
                EditorKit.Wire(ext, "nozzle", nozzle);
                EditorKit.Wire(ext, "aimPose", aimPose);
                EditorKit.Wire(ext, "gaugeNeedle", needle);
                EditorKit.Wire(ext, "hose", hoseLine);
                EditorKit.Wire(ext, "hoseRoot", hoseRoot);
                EditorKit.Wire(ext, "jet", jet);
                EditorKit.Wire(ext, "impact", impact);
                EditorKit.Wire(ext, "dischargeAudio", hiss);
                EditorKit.Wire(ext, "oneShotAudio", oneShot);
                EditorKit.Wire(ext, "pinClip", AssetDatabase.LoadAssetAtPath<AudioClip>(KenneySfx + "impactMetal_light_002.ogg"));
                EditorKit.Wire(ext, "emptyClip", AssetDatabase.LoadAssetAtPath<AudioClip>(KenneySfx + "impactTin_medium_000.ogg"));
                EditorKit.WireArray(ext, "highlightRenderers", new Object[] { bodyGo.GetComponent<Renderer>() });
                var xr = root.AddComponent<XRGrabInteractable>();
                xr.attachTransform = grip;
                xr.useDynamicAttach = false;
                xr.colliders.Clear();
                xr.colliders.Add(capsule);
                xr.colliders.Add(head);
                root.AddComponent<XRInteractableBridge>();
                ext.UpdateHose();
                if (layer >= 0) foreach (var c in root.GetComponentsInChildren<Collider>(true)) c.gameObject.layer = layer;
                return PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/" + prefabName + ".prefab");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static ParticleSystem MakeJet(Transform nozzle, Material mat, EquipmentDefinition def)
        {
            var ps = FireAssetsBuilder.MakePS("Jet", nozzle, mat);
            ps.transform.localRotation = Quaternion.identity;
            var main = ps.main;
            main.playOnAwake = true;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 600;
            var em = ps.emission;
            em.enabled = false;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.radius = 0.008f;
            sh.rotation = Vector3.zero;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            switch (def.agent)
            {
                case ExtinguishingAgent.CO2:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
                    main.startSpeed = 6f; main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
                    main.gravityModifier = -0.05f; em.rateOverTime = 160f; sh.angle = 14f;
                    sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.4f, 1f, 3.5f));
                    break;
                case ExtinguishingAgent.DryPowder:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
                    main.startSpeed = 8f; main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.2f);
                    main.gravityModifier = 0.05f; em.rateOverTime = 180f; sh.angle = 12f;
                    sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.4f, 1f, 4f));
                    break;
                case ExtinguishingAgent.Foam:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.8f);
                    main.startSpeed = 7f; main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.08f);
                    main.gravityModifier = 0.7f; em.rateOverTime = 220f; sh.angle = 6f;
                    sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.8f, 1f, 1.8f));
                    break;
                default:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.7f);
                    main.startSpeed = 8.5f; main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.05f);
                    main.gravityModifier = 0.75f; em.rateOverTime = 300f; sh.angle = 5f;
                    sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.2f));
                    var r = ps.GetComponent<ParticleSystemRenderer>();
                    r.renderMode = ParticleSystemRenderMode.Stretch;
                    r.velocityScale = 0.04f;
                    r.lengthScale = 1.2f;
                    break;
            }
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = FireAssetsBuilder.Grad(Color.white, Color.white, 0.9f, 0.8f, 0.4f, 0f);
            ps.GetComponent<ParticleSystemRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            var q = ps.gameObject.AddComponent<FireQualityParticles>();
            q.questRateScale = 0.5f;
            return ps;
        }

        static void ConfigureImpact(ParticleSystem ps, ExtinguishingAgent agent)
        {
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
            main.gravityModifier = agent == ExtinguishingAgent.DryPowder ? 0.02f : -0.12f;
            main.maxParticles = 300;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.15f;
            var sol = ps.sizeOverLifetime; sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.2f));
            var col = ps.colorOverLifetime; col.enabled = true;
            col.color = FireAssetsBuilder.Grad(Color.white, Color.white, 0.6f, 0.5f, 0.25f, 0f);
            ps.GetComponent<ParticleSystemRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------------ hose reel (RIA)

        static void BuildHoseReel(EquipmentDefinition def, JetFx fx)
        {
            var root = new GameObject("HoseReel");
            try
            {
                var red = EditorKit.Mat("HoseReel_Red", new Color(0.7f, 0.05f, 0.04f), 0.6f, 0.2f);
                var steel = EditorKit.Mat("Ext_Steel", new Color(0.75f, 0.76f, 0.78f), 0.75f, 0.9f);
                var hoseMat = EditorKit.Mat("HoseReel_Hose", new Color(0.62f, 0.05f, 0.04f), 0.3f);
                var black = EditorKit.Mat("Ext_BlackRubber", new Color(0.03f, 0.03f, 0.03f), 0.35f);
                // Wall plate + drum with coiled hose (lathe) + valve wheel.
                EditorKit.Part("WallPlate", PrimitiveType.Cube, root.transform, new Vector3(0f, 1.25f, -0.01f), new Vector3(0.7f, 0.75f, 0.02f), red);
                var drum = new GameObject("Drum");
                drum.transform.SetParent(root.transform, false);
                drum.transform.localPosition = new Vector3(0f, 1.25f, 0.12f);
                drum.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                drum.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.Lathe(new[]
                {
                    new Vector2(0f, -0.11f), new Vector2(0.3f, -0.11f), new Vector2(0.3f, -0.1f), new Vector2(0.12f, -0.1f), new Vector2(0.12f, 0.1f),
                    new Vector2(0.06f, 0.11f), new Vector2(0f, 0.11f)
                }, 40, false, false), "M_ReelDrum");
                // Open front flange: rim ring + four spokes, so the coiled hose stays visible.
                var rim = new GameObject("FrontRim");
                rim.transform.SetParent(drum.transform, false);
                rim.transform.localPosition = new Vector3(0f, 0.105f, 0f);
                rim.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                rim.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.Torus(0.29f, 0.01f, 40, 8), "M_ReelRim");
                rim.AddComponent<MeshRenderer>().sharedMaterial = red;
                for (int sp = 0; sp < 4; sp++)
                    EditorKit.Part("Spoke" + sp, PrimitiveType.Cube, drum.transform, new Vector3(0f, 0.105f, 0f), new Vector3(0.58f, 0.012f, 0.025f), red, new Vector3(0f, sp * 45f, 0f));
                drum.AddComponent<MeshRenderer>().sharedMaterial = red;
                for (int i = 0; i < 6; i++)
                {
                    var coil = new GameObject("Coil" + i);
                    coil.transform.SetParent(drum.transform, false);
                    coil.transform.localPosition = new Vector3(0f, -0.08f + i * 0.032f, 0f);
                    coil.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    coil.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.Torus(0.2f, 0.016f, 32, 8), "M_HoseCoil");
                    coil.AddComponent<MeshRenderer>().sharedMaterial = hoseMat;
                }
                EditorKit.Part("ValveWheel", PrimitiveType.Cylinder, root.transform, new Vector3(0.3f, 1.55f, 0.06f), new Vector3(0.1f, 0.01f, 0.1f), steel, new Vector3(90f, 0f, 0f));
                TextKit.Label(root.transform, "Title", "RIA\nROBINET D'INCENDIE ARMÉ", new Vector3(0f, 1.7f, 0.0f), new Vector3(0f, 180f, 0f), 0.03f, Color.white, 0.68f, 0.12f);

                // Branch (nozzle) the player grabs: an Extinguisher with unlimited water, tethered to the reel.
                var branch = new GameObject("Branch");
                branch.transform.SetParent(root.transform, false);
                branch.transform.localPosition = new Vector3(-0.25f, 1.0f, 0.18f);
                var bodyMesh = ProcMesh.Save(ProcMesh.Lathe(new[]
                {
                    new Vector2(0.022f, 0f), new Vector2(0.026f, 0.02f), new Vector2(0.024f, 0.16f), new Vector2(0.018f, 0.2f), new Vector2(0.012f, 0.24f)
                }, 20, true, true), "M_HoseBranch");
                var bb = new GameObject("BranchBody");
                bb.transform.SetParent(branch.transform, false);
                bb.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                bb.AddComponent<MeshFilter>().sharedMesh = bodyMesh;
                bb.AddComponent<MeshRenderer>().sharedMaterial = red;
                var nozzlePivot = EditorKit.Pivot("NozzlePivot", branch.transform, Vector3.zero);
                var nozzle = EditorKit.Pivot("Nozzle", nozzlePivot, new Vector3(0f, 0f, 0.25f));
                var hoseRoot = EditorKit.Pivot("HoseRoot", root.transform, new Vector3(0f, 1.05f, 0.15f));
                var hoseLine = hoseRoot.gameObject.AddComponent<LineRenderer>();
                hoseLine.useWorldSpace = false; hoseLine.widthMultiplier = 0.032f; hoseLine.sharedMaterial = hoseMat; hoseLine.numCornerVertices = 3;
                var jet = MakeJet(nozzle, fx.water, def);
                var impact = FireAssetsBuilder.MakePS("Impact", branch.transform, fx.steam);
                ConfigureImpact(impact, ExtinguishingAgent.Water);
                var hiss = branch.AddComponent<AudioSource>();
                hiss.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(ProceduralMedia.AudioDir + "/SFX_Water_Sizzle_Loop.wav");
                hiss.loop = true; hiss.playOnAwake = false; hiss.spatialBlend = 1f;
                var rb = branch.AddComponent<Rigidbody>(); rb.mass = 2f; rb.isKinematic = true; rb.useGravity = false;
                var col = branch.AddComponent<CapsuleCollider>(); col.direction = 2; col.radius = 0.035f; col.height = 0.26f; col.center = new Vector3(0f, 0f, 0.12f);
                var grip = EditorKit.Pivot("GripPoint", branch.transform, new Vector3(0f, 0f, 0.06f));
                var mount = EditorKit.Pivot("Mount", branch.transform, Vector3.zero);
                var ext = branch.AddComponent<Extinguisher>();
                EditorKit.Wire(ext, "definition", def);
                EditorKit.Wire(ext, "gripPoint", grip);
                EditorKit.Wire(ext, "nozzlePivot", nozzlePivot);
                EditorKit.Wire(ext, "nozzle", nozzle);
                EditorKit.Wire(ext, "hose", hoseLine);
                EditorKit.Wire(ext, "hoseRoot", hoseRoot);
                EditorKit.Wire(ext, "tetherAnchor", hoseRoot);
                EditorKit.Wire(ext, "jet", jet);
                EditorKit.Wire(ext, "impact", impact);
                EditorKit.Wire(ext, "dischargeAudio", hiss);
                EditorKit.SetBool(ext, "dropWithPhysics", true);
                var xr = branch.AddComponent<XRGrabInteractable>();
                xr.attachTransform = grip;
                branch.AddComponent<XRInteractableBridge>();
                // Bracket holding the branch when stowed.
                var br = new GameObject("BranchHolder");
                br.transform.SetParent(root.transform, false);
                br.transform.localPosition = branch.transform.localPosition;
                var bracket = br.AddComponent<EquipmentBracket>();
                EditorKit.Wire(bracket, "snapPoint", br.transform);
                EditorKit.SetString(bracket, "acceptPrefix", "EQUIP_EXT_HOSE");
                EditorKit.Wire(bracket, "startItem", ext);
                ext.UpdateHose();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/HoseReel.prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }

        // ------------------------------------------------------------------ bracket

        static void BuildBracket()
        {
            var root = new GameObject("Bracket_Extinguisher");
            try
            {
                var steel = EditorKit.Mat("Bracket_Steel", new Color(0.25f, 0.26f, 0.28f), 0.55f, 0.8f);
                EditorKit.Part("BackPlate", PrimitiveType.Cube, root.transform, new Vector3(0f, 0f, 0.005f), new Vector3(0.07f, 0.16f, 0.01f), steel);
                EditorKit.Part("Hook", PrimitiveType.Cube, root.transform, new Vector3(0f, 0.04f, 0.035f), new Vector3(0.05f, 0.012f, 0.06f), steel);
                EditorKit.Part("Lip", PrimitiveType.Cube, root.transform, new Vector3(0f, 0.055f, 0.065f), new Vector3(0.05f, 0.03f, 0.008f), steel);
                EditorKit.Part("StrapL", PrimitiveType.Cube, root.transform, new Vector3(-0.05f, -0.04f, 0.04f), new Vector3(0.01f, 0.025f, 0.08f), steel);
                EditorKit.Part("StrapR", PrimitiveType.Cube, root.transform, new Vector3(0.05f, -0.04f, 0.04f), new Vector3(0.01f, 0.025f, 0.08f), steel);
                var snap = EditorKit.Pivot("SnapPoint", root.transform, new Vector3(0f, 0f, 0.012f));
                var b = root.AddComponent<EquipmentBracket>();
                EditorKit.Wire(b, "snapPoint", snap);
                EditorKit.SetString(b, "acceptPrefix", "EQUIP_EXT");
                PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/Bracket_Extinguisher.prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }

        /// <summary>
        /// Places a wall extinguisher station: bracket (hook at 1.0 m, top of unit ≤ 1.2 m), extinguisher,
        /// sign above (ISO F001) with FR/AR text, and an optional floor plinth. Facing = wall normal (out of the wall).
        /// </summary>
        public static Extinguisher PlaceExtinguisherStation(Transform parent, string prefabName, Vector3 wallPoint, Quaternion facing, bool sign = true)
        {
            var bracketPrefab = Prefab("Bracket_Extinguisher");
            var extPrefab = Prefab(prefabName);
            if (bracketPrefab == null || extPrefab == null) return null;
            var station = new GameObject("Station_" + prefabName);
            station.transform.SetParent(parent, false);
            station.transform.SetPositionAndRotation(wallPoint, facing);
            var bracket = (GameObject)PrefabUtility.InstantiatePrefab(bracketPrefab, station.transform);
            bracket.transform.localPosition = new Vector3(0f, 0.95f, 0f);
            var ext = (GameObject)PrefabUtility.InstantiatePrefab(extPrefab, station.transform);
            var snap = bracket.transform.Find("SnapPoint");
            var mount = ext.transform.Find("Mount");
            ext.transform.rotation = snap.rotation;
            ext.transform.position += snap.position - mount.position;
            var rb = ext.GetComponent<Rigidbody>();
            if (rb != null) { rb.isKinematic = true; rb.useGravity = false; }
            var comp = ext.GetComponent<Extinguisher>();
            EditorKit.Wire(bracket.GetComponent<EquipmentBracket>(), "startItem", comp);
            if (sign) FacilityKit.WallSign(station.transform, "ExtSign", FacilityKit.SignKind.Extinguisher, new Vector3(0f, 1.75f, 0.005f), Quaternion.identity, 0.2f);
            return comp;
        }

        // ------------------------------------------------------------------ fire blanket

        static void BuildBlanketStation(EquipmentDefinition def)
        {
            var root = new GameObject("FireBlanketStation");
            try
            {
                var red = EditorKit.Mat("Blanket_CaseRed", new Color(0.75f, 0.05f, 0.05f), 0.55f, 0.05f);
                var white = EditorKit.Mat("Blanket_TabWhite", new Color(0.92f, 0.9f, 0.86f), 0.2f);
                var black = EditorKit.Mat("Ext_BlackRubber", new Color(0.03f, 0.03f, 0.03f), 0.35f);
                var caseGo = new GameObject("Case");
                caseGo.transform.SetParent(root.transform, false);
                caseGo.transform.localPosition = new Vector3(0f, 1.45f, 0.045f);
                caseGo.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.RoundedBox(new Vector3(0.3f, 0.3f, 0.08f), 0.02f), "M_BlanketCase");
                caseGo.AddComponent<MeshRenderer>().sharedMaterial = red;
                var flap = EditorKit.Pivot("Flap", root.transform, new Vector3(0f, 1.3f, 0.088f));
                EditorKit.Part("FlapPanel", PrimitiveType.Cube, flap, new Vector3(0f, 0.025f, 0f), new Vector3(0.26f, 0.05f, 0.006f), red);
                TextKit.Label(caseGo.transform, "Title", "FIRE BLANKET\nCOUVERTURE ANTI-FEU\n" + ArabicShaper.Shape("بطانية الحريق"), new Vector3(0f, 0.04f, 0.042f), new Vector3(0f, 180f, 0f), 0.017f, Color.white, 0.27f, 0.13f);
                TextKit.Label(caseGo.transform, "Pull", "↓ PULL / TIRER ↓", new Vector3(0f, -0.09f, 0.042f), new Vector3(0f, 180f, 0f), 0.014f, new Color(1f, 0.9f, 0.6f), 0.27f, 0.04f);

                var blanket = new GameObject("FireBlanket");
                blanket.transform.SetParent(root.transform, false);
                blanket.transform.localPosition = new Vector3(0f, 1.27f, 0.09f);
                var folded = new GameObject("Folded");
                folded.transform.SetParent(blanket.transform, false);
                EditorKit.Part("TabL", PrimitiveType.Cube, folded.transform, new Vector3(-0.07f, -0.04f, 0f), new Vector3(0.035f, 0.09f, 0.006f), black);
                EditorKit.Part("TabR", PrimitiveType.Cube, folded.transform, new Vector3(0.07f, -0.04f, 0f), new Vector3(0.035f, 0.09f, 0.006f), black);
                EditorKit.Part("Edge", PrimitiveType.Cube, folded.transform, new Vector3(0f, 0.005f, -0.01f), new Vector3(0.24f, 0.02f, 0.02f), white);
                var cloth = new GameObject("Cloth");
                cloth.transform.SetParent(blanket.transform, false);
                var clothMf = cloth.AddComponent<MeshFilter>();
                var clothMr = cloth.AddComponent<MeshRenderer>();
                clothMr.sharedMaterial = EditorKit.Mat("Blanket_Glassfibre", new Color(0.86f, 0.84f, 0.78f), 0.15f);
                clothMr.enabled = false;
                var col = blanket.AddComponent<BoxCollider>();
                col.center = new Vector3(0f, -0.04f, 0f); col.size = new Vector3(0.22f, 0.12f, 0.05f);
                var rb = blanket.AddComponent<Rigidbody>(); rb.mass = 1f; rb.isKinematic = true; rb.useGravity = false;
                var grip = EditorKit.Pivot("GripPoint", blanket.transform, new Vector3(0f, -0.06f, 0f));
                var src = blanket.AddComponent<AudioSource>(); src.playOnAwake = false; src.spatialBlend = 1f;
                var fb = blanket.AddComponent<FireBlanket>();
                EditorKit.Wire(fb, "definition", def);
                EditorKit.Wire(fb, "gripPoint", grip);
                EditorKit.Wire(fb, "foldedVisual", folded);
                EditorKit.Wire(fb, "clothFilter", clothMf);
                EditorKit.Wire(fb, "clothRenderer", clothMr);
                EditorKit.Wire(fb, "audioSource", src);
                EditorKit.Wire(fb, "unfoldClip", AssetDatabase.LoadAssetAtPath<AudioClip>(KenneySfx + "impactSoft_medium_000.ogg"));
                EditorKit.Wire(fb, "smotherClip", AssetDatabase.LoadAssetAtPath<AudioClip>(KenneySfx + "impactSoft_heavy_000.ogg"));
                EditorKit.SetBool(fb, "snapToBrackets", false);
                var xr = blanket.AddComponent<XRGrabInteractable>();
                xr.attachTransform = grip;
                blanket.AddComponent<XRInteractableBridge>();
                var bc = root.AddComponent<FireBlanketCase>();
                EditorKit.Wire(bc, "blanket", fb);
                EditorKit.Wire(bc, "flap", flap);
                FacilityKit.WallSign(root.transform, "BlanketSign", FacilityKit.SignKind.Blanket, new Vector3(0f, 1.85f, 0.005f), Quaternion.identity, 0.2f);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/FireBlanketStation.prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }

        // ------------------------------------------------------------------ first-aid kit / gloves

        static void BuildFirstAidKit(EquipmentDefinition def)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(PH + "medical_box/medical_box.fbx");
            var root = new GameObject("FirstAidKit");
            try
            {
                Transform lid = null;
                if (model != null)
                {
                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                    PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    inst.name = "Model";
                    foreach (var t in inst.GetComponentsInChildren<Transform>(true))
                        if (t.name.ToLowerInvariant().Contains("lid")) { lid = t; break; }
                    // The lid hinges along its back edge: re-parent it under a hinge pivot there.
                    if (lid != null)
                    {
                        var lr = lid.GetComponent<Renderer>();
                        var b = lr != null ? lr.bounds : new Bounds(lid.position, Vector3.one * 0.1f);
                        var hinge = new GameObject("LidHinge").transform;
                        hinge.SetParent(lid.parent, true);
                        hinge.position = new Vector3(b.center.x, b.min.y, b.min.z);
                        hinge.rotation = root.transform.rotation;
                        lid.SetParent(hinge, true);
                        lid = hinge;
                    }
                }
                var bounds = new Bounds(root.transform.position, Vector3.zero);
                foreach (var r in root.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(r.bounds);
                if (bounds.size == Vector3.zero) bounds = new Bounds(new Vector3(0f, 0.08f, 0f), new Vector3(0.4f, 0.16f, 0.25f));
                // Contents shown when opened (dressings, gel, foil blanket, scissors).
                var contents = new GameObject("Contents");
                contents.transform.SetParent(root.transform, false);
                contents.transform.localPosition = new Vector3(bounds.center.x, bounds.max.y - 0.02f, bounds.center.z);
                EditorKit.Part("Dressings", PrimitiveType.Cube, contents.transform, new Vector3(-0.08f, 0f, 0f), new Vector3(0.08f, 0.02f, 0.1f), EditorKit.Mat("Kit_White", new Color(0.95f, 0.95f, 0.95f), 0.3f));
                EditorKit.Part("BurnGel", PrimitiveType.Cube, contents.transform, new Vector3(0.02f, 0f, 0.02f), new Vector3(0.06f, 0.025f, 0.08f), EditorKit.Mat("Kit_BurnGelBlue", new Color(0.2f, 0.5f, 0.9f), 0.5f));
                EditorKit.Part("FoilBlanket", PrimitiveType.Cube, contents.transform, new Vector3(0.1f, 0f, -0.02f), new Vector3(0.07f, 0.02f, 0.09f), EditorKit.Mat("Kit_Foil", new Color(0.85f, 0.7f, 0.3f), 0.9f, 1f));
                var col = root.AddComponent<BoxCollider>();
                col.center = bounds.center - root.transform.position; col.size = bounds.size;
                var rb = root.AddComponent<Rigidbody>(); rb.mass = 1.5f; rb.interpolation = RigidbodyInterpolation.Interpolate;
                var grip = EditorKit.Pivot("GripPoint", root.transform, new Vector3(bounds.center.x, bounds.max.y, bounds.center.z));
                var kit = root.AddComponent<EquipmentCase>();
                EditorKit.Wire(kit, "definition", def);
                EditorKit.Wire(kit, "gripPoint", grip);
                EditorKit.Wire(kit, "lid", lid);
                EditorKit.Wire(kit, "contents", contents);
                var xr = root.AddComponent<XRGrabInteractable>();
                xr.attachTransform = grip;
                root.AddComponent<XRInteractableBridge>();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/FirstAidKit.prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }

        static void BuildGloves(EquipmentDefinition def)
        {
            var root = new GameObject("GlovesBox");
            try
            {
                var box = new GameObject("Box");
                box.transform.SetParent(root.transform, false);
                box.transform.localPosition = new Vector3(0f, 0.045f, 0f);
                box.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.RoundedBox(new Vector3(0.24f, 0.09f, 0.12f), 0.006f), "M_GloveBox");
                box.AddComponent<MeshRenderer>().sharedMaterial = EditorKit.Mat("Gloves_BoxWhite", new Color(0.93f, 0.95f, 0.98f), 0.35f);
                EditorKit.Part("Band", PrimitiveType.Cube, root.transform, new Vector3(0f, 0.045f, 0.0605f), new Vector3(0.24f, 0.03f, 0.002f), EditorKit.Mat("Gloves_Blue", new Color(0.15f, 0.45f, 0.9f), 0.4f));
                EditorKit.Part("GloveTuft", PrimitiveType.Sphere, root.transform, new Vector3(0f, 0.095f, 0f), new Vector3(0.07f, 0.03f, 0.05f), EditorKit.Mat("Gloves_Nitrile", new Color(0.35f, 0.55f, 0.95f), 0.5f));
                TextKit.Label(root.transform, "Text", "NITRILE  M\nGANTS / GLOVES", new Vector3(0f, 0.045f, 0.0625f), new Vector3(0f, 180f, 0f), 0.012f, new Color(0.1f, 0.2f, 0.5f), 0.22f, 0.05f);
                var col = root.AddComponent<BoxCollider>(); col.center = new Vector3(0f, 0.05f, 0f); col.size = new Vector3(0.24f, 0.1f, 0.12f);
                var rb = root.AddComponent<Rigidbody>(); rb.mass = 0.3f;
                var grip = EditorKit.Pivot("GripPoint", root.transform, new Vector3(0f, 0.09f, 0f));
                var g = root.AddComponent<Gloves>();
                EditorKit.Wire(g, "definition", def);
                EditorKit.Wire(g, "gripPoint", grip);
                var xr = root.AddComponent<XRGrabInteractable>(); xr.attachTransform = grip;
                root.AddComponent<XRInteractableBridge>();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/GlovesBox.prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }

        // ------------------------------------------------------------------ AED (detailed multi-part build)

        static void BuildAed(EquipmentDefinition def)
        {
            var root = new GameObject("AED");
            try
            {
                var green = EditorKit.Mat("AED_ShellGreen", new Color(0.05f, 0.55f, 0.32f), 0.55f);
                var yellow = EditorKit.Mat("AED_FaceYellow", new Color(0.97f, 0.82f, 0.1f), 0.45f);
                var dark = EditorKit.Mat("AED_Dark", new Color(0.08f, 0.08f, 0.09f), 0.5f);
                var white = EditorKit.Mat("AED_PadWhite", new Color(0.95f, 0.95f, 0.95f), 0.3f);
                var shell = new GameObject("Shell");
                shell.transform.SetParent(root.transform, false);
                shell.transform.localPosition = new Vector3(0f, 0.06f, 0f);
                shell.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.RoundedBox(new Vector3(0.3f, 0.12f, 0.26f), 0.035f), "M_AedShell");
                shell.AddComponent<MeshRenderer>().sharedMaterial = green;
                var lid = EditorKit.Pivot("LidHinge", root.transform, new Vector3(0f, 0.12f, -0.13f));
                var lidPanel = new GameObject("Lid");
                lidPanel.transform.SetParent(lid, false);
                lidPanel.transform.localPosition = new Vector3(0f, 0.012f, 0.13f);
                lidPanel.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.RoundedBox(new Vector3(0.29f, 0.025f, 0.25f), 0.03f), "M_AedLid");
                lidPanel.AddComponent<MeshRenderer>().sharedMaterial = green;
                EditorKit.Part("LidSign", PrimitiveType.Quad, lidPanel.transform, new Vector3(0f, 0.0135f, 0f), new Vector3(0.12f, 0.12f, 1f),
                    TexMat("AED_SignTex", SignArt.AedSign(), 0.4f), new Vector3(90f, 0f, 0f), false, false);
                EditorKit.Part("Face", PrimitiveType.Cube, root.transform, new Vector3(0f, 0.121f, 0f), new Vector3(0.24f, 0.004f, 0.2f), yellow, null, false, false);
                EditorKit.Part("Screen", PrimitiveType.Cube, root.transform, new Vector3(-0.05f, 0.124f, -0.04f), new Vector3(0.09f, 0.003f, 0.06f),
                    EditorKit.Mat("AED_Screen", new Color(0.05f, 0.1f, 0.12f), 0.9f, 0f, new Color(0.2f, 0.6f, 0.5f)), null, false, false);
                var shock = EditorKit.Part("ShockButton", PrimitiveType.Cylinder, root.transform, new Vector3(0.07f, 0.125f, 0.02f), new Vector3(0.05f, 0.006f, 0.05f),
                    EditorKit.Mat("AED_ShockOrange", new Color(0.95f, 0.45f, 0.05f), 0.6f, 0f, Color.black), null, false, false);
                EditorKit.Part("OnButton", PrimitiveType.Cylinder, root.transform, new Vector3(-0.08f, 0.125f, 0.06f), new Vector3(0.03f, 0.005f, 0.03f),
                    EditorKit.Mat("AED_OnGreen", new Color(0.1f, 0.7f, 0.3f), 0.6f, 0f, new Color(0.1f, 0.8f, 0.3f)), null, false, false);
                EditorKit.Part("PadA", PrimitiveType.Cube, root.transform, new Vector3(-0.06f, 0.126f, 0.075f), new Vector3(0.08f, 0.004f, 0.05f), white, new Vector3(0f, 10f, 0f), false, false);
                EditorKit.Part("PadB", PrimitiveType.Cube, root.transform, new Vector3(0.01f, 0.126f, 0.08f), new Vector3(0.08f, 0.004f, 0.05f), white, new Vector3(0f, -8f, 0f), false, false);
                var handle = ProcMesh.Save(ProcMesh.Tube(new[] { new Vector3(-0.07f, 0.12f, -0.1f), new Vector3(-0.06f, 0.17f, -0.1f), new Vector3(0.06f, 0.17f, -0.1f), new Vector3(0.07f, 0.12f, -0.1f) }, 0.012f, 8, 4), "M_AedHandle");
                var hg = new GameObject("Handle"); hg.transform.SetParent(root.transform, false);
                hg.AddComponent<MeshFilter>().sharedMesh = handle; hg.AddComponent<MeshRenderer>().sharedMaterial = dark;
                TextKit.Label(root.transform, "Brand", "DAE • AED • " + ArabicShaper.Shape("مزيل الرجفان"), new Vector3(0f, 0.06f, 0.131f), new Vector3(0f, 180f, 0f), 0.016f, Color.white, 0.28f, 0.03f);
                var col = root.AddComponent<BoxCollider>(); col.center = new Vector3(0f, 0.07f, 0f); col.size = new Vector3(0.3f, 0.15f, 0.26f);
                var rb = root.AddComponent<Rigidbody>(); rb.mass = 2.2f; rb.interpolation = RigidbodyInterpolation.Interpolate;
                var grip = EditorKit.Pivot("GripPoint", root.transform, new Vector3(0f, 0.17f, -0.1f));
                var src = root.AddComponent<AudioSource>(); src.playOnAwake = false; src.spatialBlend = 1f;
                var aed = root.AddComponent<Project.FirstAid.AedUnit>();
                EditorKit.Wire(aed, "definition", def);
                EditorKit.Wire(aed, "gripPoint", grip);
                EditorKit.Wire(aed, "lid", lid);
                EditorKit.Wire(aed, "shockButton", shock.GetComponent<Renderer>());
                EditorKit.Wire(aed, "voice", src);
                EditorKit.Wire(aed, "beep", AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/Imported/Kenney/InterfaceSounds/Audio/bong_001.ogg"));
                var shockMat = shock.GetComponent<Renderer>().sharedMaterial; shockMat.EnableKeyword("_EMISSION");
                var xr = root.AddComponent<XRGrabInteractable>(); xr.attachTransform = grip;
                root.AddComponent<XRInteractableBridge>();
                FacilityKit.SetLayer(root, "Interactable");
                PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/AED.prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
