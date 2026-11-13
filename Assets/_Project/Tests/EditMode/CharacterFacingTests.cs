using NUnit.Framework;
using Project.EditorTools;
using UnityEngine;

namespace Project.Tests
{
    /// <summary>Every character prefab faces root +Z in bind pose, walk, run and sit (CharacterFacingValidator).</summary>
    public class CharacterFacingTests
    {
        [Test]
        public void AllCharacterPrefabs_FaceRootForward()
        {
            var fails = CharacterFacingValidator.Validate(out var report, out var samples);
            Debug.Log(report);
            Assert.Greater(samples.Count, 8, "expected the NPC prefabs and the player avatar");
            Assert.IsEmpty(fails, string.Join("\n", fails) + "\n" + report);
        }
    }
}
