using NUnit.Framework;
using Project.EditorTools;

namespace Project.Tests
{
    /// <summary>No text in scenes, prefabs, data assets or runtime code uses a character its font cannot draw.</summary>
    public class GlyphTests
    {
        [Test]
        public void AllTexts_HaveGlyphsInTheirFonts()
        {
            var fails = GlyphValidator.Validate();
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }
    }
}
