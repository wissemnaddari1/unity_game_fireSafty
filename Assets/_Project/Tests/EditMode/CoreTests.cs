using System;
using NUnit.Framework;
using Project.Core;

namespace Project.Tests
{
    public class CameraModeStateTests
    {
        [Test]
        public void Desktop_TogglesBetweenFirstAndThirdPerson()
        {
            var s = new CameraModeState(PlatformMode.Desktop);
            Assert.AreEqual(ViewMode.FirstPerson, s.View);
            Assert.IsTrue(s.Toggle());
            Assert.AreEqual(ViewMode.ThirdPerson, s.View);
            Assert.IsTrue(s.Toggle());
            Assert.AreEqual(ViewMode.FirstPerson, s.View);
        }

        [Test]
        public void VR_IsAlwaysFirstPerson()
        {
            var s = new CameraModeState(PlatformMode.VR, ViewMode.ThirdPerson);
            Assert.AreEqual(ViewMode.FirstPerson, s.View);
            Assert.IsFalse(s.Toggle());
            Assert.IsFalse(s.Set(ViewMode.ThirdPerson));
            Assert.AreEqual(ViewMode.FirstPerson, s.View);
        }

        [Test]
        public void SwitchingToVR_ForcesFirstPerson_AndRaisesEvent()
        {
            var s = new CameraModeState(PlatformMode.Desktop, ViewMode.ThirdPerson);
            int events = 0;
            s.Changed += _ => events++;
            s.SetPlatform(PlatformMode.VR);
            Assert.AreEqual(ViewMode.FirstPerson, s.View);
            Assert.AreEqual(1, events);
        }

        [Test]
        public void Locked_PreventsToggle()
        {
            var s = new CameraModeState(PlatformMode.Desktop) { Locked = true };
            Assert.IsFalse(s.Toggle());
            Assert.AreEqual(ViewMode.FirstPerson, s.View);
        }
    }

    public class StanceRulesTests
    {
        [Test]
        public void EyeHeight_DecreasesFromStandToCrawl()
        {
            float stand = StanceRules.Get(Stance.Stand).EyeHeight;
            float crouch = StanceRules.Get(Stance.Crouch).EyeHeight;
            float crawl = StanceRules.Get(Stance.Crawl).EyeHeight;
            Assert.Greater(stand, crouch);
            Assert.Greater(crouch, crawl);
            Assert.Less(crawl, 0.6f, "crawling eyes must be well below a 1 m smoke layer");
        }

        [Test]
        public void Sprint_OnlyWhenStanding()
        {
            Assert.IsTrue(StanceRules.CanSprint(Stance.Stand));
            Assert.IsFalse(StanceRules.CanSprint(Stance.Crouch));
            Assert.IsFalse(StanceRules.CanSprint(Stance.Crawl));
            Assert.AreEqual(StanceRules.Get(Stance.Crouch).WalkSpeed, StanceRules.Speed(Stance.Crouch, true));
            Assert.Greater(StanceRules.Speed(Stance.Stand, true), StanceRules.Speed(Stance.Stand, false));
        }

        [Test]
        public void LeavingCrawl_GoesToCrouch_NotStand()
        {
            Assert.AreEqual(Stance.Crawl, StanceRules.ToggleCrawl(Stance.Stand));
            Assert.AreEqual(Stance.Crouch, StanceRules.ToggleCrawl(Stance.Crawl));
            Assert.AreEqual(Stance.Crouch, StanceRules.ToggleCrouch(Stance.Stand));
            Assert.AreEqual(Stance.Stand, StanceRules.ToggleCrouch(Stance.Crouch));
        }
    }

    public class FixedTickSchedulerTests
    {
        [Test]
        public void TenHz_ProducesExpectedTicks()
        {
            var s = new FixedTickScheduler(0.1f, 10);
            Assert.AreEqual(0, s.Advance(0.04f));
            Assert.AreEqual(2, s.Advance(0.21f)); // 0.25 accumulated
            Assert.AreEqual(0, s.Advance(0f));
            Assert.That(s.Alpha, Is.InRange(0.45f, 0.55f));
        }

        [Test]
        public void Hitch_IsCappedAndBacklogDropped()
        {
            var s = new FixedTickScheduler(0.1f, 3);
            Assert.AreEqual(3, s.Advance(2.0f));
            Assert.Less(s.Alpha, 1f);
            Assert.LessOrEqual(s.Advance(0.05f), 1);
        }
    }

    public class PoolTests
    {
        sealed class Item { }

        [Test]
        public void Prewarm_ThenGet_ReusesInstances()
        {
            int created = 0;
            var pool = new Pool<Item>(() => { created++; return new Item(); }, prewarm: 4);
            Assert.AreEqual(4, created);
            var a = pool.Get();
            pool.Release(a);
            var b = pool.Get();
            Assert.AreSame(a, b);
            Assert.AreEqual(4, created);
            Assert.AreEqual(1, pool.CountActive);
        }

        [Test]
        public void DoubleRelease_Throws()
        {
            var pool = new Pool<Item>(() => new Item());
            var a = pool.Get();
            pool.Release(a);
            Assert.Throws<InvalidOperationException>(() => pool.Release(a));
        }
    }

    public class DecisionLogTests
    {
        [Test]
        public void RingBuffer_KeepsNewestEntries()
        {
            var log = new DecisionLog(3);
            double t = 0;
            log.Clock = () => t;
            for (int i = 0; i < 5; i++) { t = i; log.Add("C" + i); }
            Assert.AreEqual(3, log.Count);
            Assert.AreEqual(5, log.TotalAdded);
            Assert.AreEqual("C2", log[0].Code);
            Assert.AreEqual("C4", log[2].Code);
            Assert.AreEqual(4d, log[2].Time);
        }

        [Test]
        public void Counts_BySeverityAndCode()
        {
            var log = new DecisionLog(16);
            log.Add("WRONG_EXT", null, DecisionSeverity.Error);
            log.Add("WRONG_EXT", null, DecisionSeverity.Error);
            log.Add("ALARM", null, DecisionSeverity.Good);
            Assert.AreEqual(2, log.CountBySeverity(DecisionSeverity.Error));
            Assert.AreEqual(2, log.CountByCode("WRONG_EXT"));
            Assert.AreEqual(1, log.CountByCode("ALARM"));
            log.Clear();
            Assert.AreEqual(0, log.Count);
        }

        [Test]
        public void EntryAdded_EventFires()
        {
            var log = new DecisionLog(4);
            string got = null;
            log.EntryAdded += e => got = e.Code;
            log.Add("GRAB");
            Assert.AreEqual("GRAB", got);
        }
    }

    public class ComfortTests
    {
        [Test]
        public void FlashFrequency_IsClampedTo3Hz()
        {
            Assert.AreEqual(3f, ComfortSettings.ClampFlashHz(8f, 3f));
            Assert.AreEqual(1.5f, ComfortSettings.ClampFlashHz(1.5f, 3f));
            Assert.AreEqual(0f, ComfortSettings.ClampFlashHz(-1f, 3f));
        }
    }
}
