using System.Text;
using Project.Fire;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Project.EditorTools
{
    /// <summary>Tools > Fire > Diagnose Fire Lab: logs particle/light/smoke state of the edit-mode preview.</summary>
    public static class FireDiagnostics
    {
        [MenuItem("Tools/Fire/Diagnose Fire Lab", priority = 39)]
        public static void Diagnose()
        {
            EditorSceneManager.OpenScene(FireLabSceneBuilder.ScenePath, OpenSceneMode.Single);
            var sb = new StringBuilder("[FireDiag]\n");
            sb.Append("quality level ").Append(QualitySettings.GetQualityLevel()).Append(" names=").Append(string.Join(",", QualitySettings.names)).Append('\n');
            var fsys = Object.FindAnyObjectByType<FireSystem>();
            if (fsys != null)
            {
                var pref = new SerializedObject(fsys).FindProperty("visualPrefab").objectReferenceValue;
                sb.Append("FireSystem.visualPrefab=").Append(pref != null ? pref.name : "NULL").Append('\n');
            }
            foreach (var f in Object.FindObjectsByType<FuelObject>())
                if (f.startsBurning) sb.Append("startsBurning fuel ").Append(f.name).Append(" point children=").Append(f.PointTransform(0).childCount).Append('\n');
            foreach (var p in Object.FindObjectsByType<FirePreview>(FindObjectsInactive.Include))
            {
                sb.Append("Preview ").Append(p.transform.parent != null ? p.transform.parent.name : "-").Append(" active=").Append(p.gameObject.activeInHierarchy)
                  .Append(" pos=").Append(p.transform.position).Append('\n');
                foreach (var ps in p.GetComponentsInChildren<ParticleSystem>(true))
                {
                    ps.Simulate(2f, false, true, true);
                    var r = ps.GetComponent<ParticleSystemRenderer>();
                    sb.Append("  ").Append(ps.name).Append(" rate=").Append(ps.emission.rateOverTimeMultiplier.ToString("0.0"))
                      .Append(" size=").Append(ps.main.startSizeMultiplier.ToString("0.00"))
                      .Append(" sizeMode=").Append(ps.main.startSize.mode)
                      .Append(" count=").Append(ps.particleCount)
                      .Append(" mat=").Append(r.sharedMaterial != null ? r.sharedMaterial.name + "/" + r.sharedMaterial.shader.name : "NULL")
                      .Append(" enabled=").Append(r.enabled).Append('\n');
                }
                foreach (var l in p.GetComponentsInChildren<Light>(true))
                    sb.Append("  light ").Append(l.enabled).Append(" I=").Append(l.intensity).Append(" range=").Append(l.range).Append('\n');
            }
            foreach (var s in Object.FindObjectsByType<SmokeLayerVisual>(FindObjectsInactive.Include))
            {
                sb.Append("Smoke ").Append(s.name).Append(" children=").Append(s.transform.childCount).Append('\n');
                foreach (Transform c in s.transform)
                {
                    var r = c.GetComponent<Renderer>();
                    if (r == null) continue;
                    var mpb = new MaterialPropertyBlock();
                    r.GetPropertyBlock(mpb);
                    sb.Append("  ").Append(c.name).Append(" active=").Append(c.gameObject.activeSelf).Append(" y=").Append(c.position.y.ToString("0.00"))
                      .Append(" a=").Append(mpb.GetColor("_BaseColor").a.ToString("0.00"))
                      .Append(" mat=").Append(r.sharedMaterial != null ? r.sharedMaterial.name : "NULL").Append('\n');
                }
            }
            Debug.Log(sb.ToString());
        }
    }
}
