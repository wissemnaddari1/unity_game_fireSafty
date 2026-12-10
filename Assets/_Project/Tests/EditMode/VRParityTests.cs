using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Project.FS.XR;
using UnityEngine.InputSystem;

namespace Project.Tests
{
    /// <summary>
    /// Desktop ↔ VR parity: every keyboard / mouse control read anywhere in the game code has a VR twin in
    /// <see cref="DesktopActionCatalog"/>, and that twin's handler type exists.
    /// </summary>
    public sealed class VRParityTests
    {
        static readonly Regex s_Key = new Regex(@"\bKey\.([A-Za-z0-9]+)\b");
        static readonly Regex s_Path = new Regex("\"(<(?:Keyboard|Mouse)>/[A-Za-z]+)\"");

        static IEnumerable<string> Sources() =>
            Directory.GetFiles("Assets/_Project/Scripts", "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Replace('\\', '/').Contains("/FS/XR/VR/DesktopActionCatalog.cs"))
                // The XR simulator's keys stand in for the VR controllers themselves: they are not desktop controls.
                .Where(f => !Path.GetFileName(f).StartsWith("VRSimulator"));

        static HashSet<string> DesktopControls()
        {
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Sources())
            {
                string s = File.ReadAllText(f);
                foreach (Match m in s_Key.Matches(s))
                    if (Enum.TryParse(m.Groups[1].Value, false, out Key k) && k != Key.None) found.Add(k.ToString());
                foreach (Match m in s_Path.Matches(s)) found.Add(m.Groups[1].Value);
            }
            return found;
        }

        [Test]
        public void EveryDesktopControl_HasAVRTwin()
        {
            var controls = DesktopControls();
            Assert.That(controls.Count, Is.GreaterThan(30), "scan found too few controls: " + string.Join(", ", controls));
            var missing = controls.Where(c => DesktopActionCatalog.Find(c) == null).ToList();
            Assert.That(missing, Is.Empty, "desktop controls with no VR twin in DesktopActionCatalog: " + string.Join(", ", missing));
        }

        [Test]
        public void EveryVRTwin_HandlerTypeExists()
        {
            // The project's own (player) assemblies, as Unity compiles them: not AppDomain.GetAssemblies (may list unloaded ones).
            var types = UnityEditor.Compilation.CompilationPipeline.GetAssemblies(UnityEditor.Compilation.AssembliesType.PlayerWithoutTestAssemblies)
                .Select(a => { try { return System.Reflection.Assembly.Load(a.name); } catch { return null; } })
                .Where(a => a != null)
                .SelectMany(a => { try { return a.GetTypes(); } catch { return Type.EmptyTypes; } })
                .Select(t => t.FullName).ToHashSet();
            var bad = DesktopActionCatalog.All.Where(e => string.IsNullOrEmpty(e.handler) || !types.Contains(e.handler))
                .Select(e => e.desktop + " → " + e.handler).ToList();
            Assert.That(bad, Is.Empty, "VR handler types missing: " + string.Join("; ", bad));
            Assert.That(DesktopActionCatalog.All.Where(e => !string.IsNullOrEmpty(e.exempt)).Select(e => e.desktop), Is.EquivalentTo(new[] { "<Keyboard>/v" }),
                "only the third-person view has no VR twin");
        }

        [Test]
        public void WristMenu_CoversEveryDebugKey()
        {
            // The debug page's keys, and the victim / MIST pages added by first aid.
            var keys = new HashSet<Key>();
            foreach (var e in DesktopActionCatalog.All)
                if (e.handler == typeof(VRWristMenu).FullName && Enum.TryParse(e.desktop, out Key k)) keys.Add(k);
            foreach (var k in new[] { Key.F1, Key.F2, Key.F9, Key.F10, Key.M, Key.H, Key.Digit1, Key.I, Key.D, Key.Enter, Key.Escape })
                Assert.That(keys, Does.Contain(k), k + " has no wrist-menu twin");
        }
    }
}
