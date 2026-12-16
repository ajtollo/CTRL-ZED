using System;
using System.Collections.Generic;
using CtrlZed.Logic.Save;
using NUnit.Framework;

namespace CtrlZed.Tests.Save
{
    public class SaveDataV2Tests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 17, 10, 30, 0, DateTimeKind.Utc);

        [Test]
        public void CreateNew_HasExpectedDefaults()
        {
            var data = SaveDataV2.CreateNew(Now);

            Assert.AreEqual(2, data.version);
            Assert.AreEqual(0, data.coins);
            Assert.AreEqual(0, data.drives);
            CollectionAssert.AreEqual(new[] { "defender", "enforcer" }, data.unlockedClassIds);
            Assert.IsNotNull(data.classLevels);
            Assert.IsEmpty(data.classLevels);
            Assert.AreEqual(0, data.osHealthLevel);
            Assert.AreEqual(0, data.osRegenLevel);
            Assert.IsNotNull(data.unlockedPerkIds);
            Assert.IsEmpty(data.unlockedPerkIds);
            Assert.IsNotNull(data.clearedStageIds);
            Assert.IsEmpty(data.clearedStageIds);
            Assert.AreEqual(0, data.bestEndlessWave);
            Assert.IsFalse(data.completedFirstRun);
            Assert.AreEqual(Now.Ticks, data.lastSaveUtcTicks);
            Assert.AreEqual(Now, data.LastSaveUtc());
        }

        [Test]
        public void CreateNew_IsValid()
        {
            Assert.IsEmpty(SaveDataV2.CreateNew(Now).Validate());
        }

        [Test]
        public void CreateNew_ReturnsIndependentLists()
        {
            var a = SaveDataV2.CreateNew(Now);
            var b = SaveDataV2.CreateNew(Now);
            a.UnlockClass("hacker");
            Assert.IsFalse(b.IsClassUnlocked("hacker"));
        }

        [Test]
        public void CreateNew_LocalTime_StoredAsUtc()
        {
            var local = new DateTime(2026, 12, 17, 10, 30, 0, DateTimeKind.Local);
            var data = SaveDataV2.CreateNew(local);
            Assert.AreEqual(local.ToUniversalTime().Ticks, data.lastSaveUtcTicks);
        }

        [Test]
        public void GetOrCreateClassLevels_CreatesOnceThenReturnsSameEntry()
        {
            var data = SaveDataV2.CreateNew(Now);

            var first = data.GetOrCreateClassLevels("defender");
            first.attackLevel = 3;
            var second = data.GetOrCreateClassLevels("defender");

            Assert.AreSame(first, second);
            Assert.AreEqual(1, data.classLevels.Count);
            Assert.AreEqual("defender", second.classId);
            Assert.AreEqual(3, second.attackLevel);
            Assert.AreEqual(0, second.healthLevel);
        }

        [Test]
        public void GetOrCreateClassLevels_NullList_IsCreated()
        {
            var data = SaveDataV2.CreateNew(Now);
            data.classLevels = null;
            var entry = data.GetOrCreateClassLevels("analyst");
            Assert.AreEqual(1, data.classLevels.Count);
            Assert.AreSame(entry, data.classLevels[0]);
        }

        [Test]
        public void MarkStageCleared_NoDuplicates_ReturnsTrueOnlyFirstTime()
        {
            var data = SaveDataV2.CreateNew(Now);

            Assert.IsFalse(data.IsStageCleared("s1-1"));
            Assert.IsTrue(data.MarkStageCleared("s1-1"));
            Assert.IsFalse(data.MarkStageCleared("s1-1"));
            Assert.IsTrue(data.IsStageCleared("s1-1"));
            Assert.AreEqual(1, data.clearedStageIds.Count);
        }

        [Test]
        public void UnlockClass_NoDuplicates()
        {
            var data = SaveDataV2.CreateNew(Now);

            Assert.IsFalse(data.UnlockClass("defender"));
            Assert.IsTrue(data.UnlockClass("hacker"));
            Assert.IsFalse(data.UnlockClass("hacker"));
            CollectionAssert.AreEqual(new[] { "defender", "enforcer", "hacker" }, data.unlockedClassIds);
        }

        [Test]
        public void UnlockPerk_NoDuplicates()
        {
            var data = SaveDataV2.CreateNew(Now);
            Assert.IsTrue(data.UnlockPerk("coin-bonus"));
            Assert.IsFalse(data.UnlockPerk("coin-bonus"));
            Assert.IsTrue(data.IsPerkUnlocked("coin-bonus"));
            Assert.AreEqual(1, data.unlockedPerkIds.Count);
        }

        [Test]
        public void Helpers_RejectEmptyIds()
        {
            var data = SaveDataV2.CreateNew(Now);
            Assert.Throws<ArgumentException>(() => data.MarkStageCleared(""));
            Assert.Throws<ArgumentException>(() => data.UnlockClass(null));
            Assert.Throws<ArgumentException>(() => data.GetOrCreateClassLevels(""));
            Assert.IsFalse(data.IsStageCleared(null));
        }

        [Test]
        public void Validate_RepairsNullLists()
        {
            var data = SaveDataV2.CreateNew(Now);
            data.unlockedClassIds = null;
            data.classLevels = null;
            data.unlockedPerkIds = null;
            data.clearedStageIds = null;

            List<string> repairs = data.Validate();

            Assert.IsNotNull(data.classLevels);
            Assert.IsNotNull(data.unlockedPerkIds);
            Assert.IsNotNull(data.clearedStageIds);
            CollectionAssert.AreEqual(new[] { "defender", "enforcer" }, data.unlockedClassIds);
            // 4 null lists + starting classes restored
            Assert.AreEqual(5, repairs.Count);
        }

        [Test]
        public void Validate_RepairsNegativeNumbers()
        {
            var data = SaveDataV2.CreateNew(Now);
            data.coins = -5;
            data.drives = -1;
            data.osHealthLevel = -2;
            data.osRegenLevel = -3;
            data.bestEndlessWave = -4;
            data.lastSaveUtcTicks = -100;
            var levels = data.GetOrCreateClassLevels("defender");
            levels.attackLevel = -1;
            levels.healthLevel = -1;
            levels.defenseLevel = -1;
            levels.fireRateLevel = -1;

            List<string> repairs = data.Validate();

            Assert.AreEqual(0, data.coins);
            Assert.AreEqual(0, data.drives);
            Assert.AreEqual(0, data.osHealthLevel);
            Assert.AreEqual(0, data.osRegenLevel);
            Assert.AreEqual(0, data.bestEndlessWave);
            Assert.AreEqual(0, data.lastSaveUtcTicks);
            Assert.AreEqual(0, levels.attackLevel);
            Assert.AreEqual(0, levels.healthLevel);
            Assert.AreEqual(0, levels.defenseLevel);
            Assert.AreEqual(0, levels.fireRateLevel);
            Assert.AreEqual(10, repairs.Count);
        }

        [Test]
        public void Validate_RemovesBadAndDuplicateEntries()
        {
            var data = SaveDataV2.CreateNew(Now);
            data.version = 0;
            data.clearedStageIds.AddRange(new[] { "s1", null, "s1", "", "s2" });
            data.unlockedClassIds.Add("defender");
            data.classLevels.Add(null);
            data.classLevels.Add(new ClassLevelsEntry("defender") { attackLevel = 2 });
            data.classLevels.Add(new ClassLevelsEntry("defender") { attackLevel = 9 });
            data.classLevels.Add(new ClassLevelsEntry(""));

            List<string> repairs = data.Validate();

            Assert.AreEqual(2, data.version);
            CollectionAssert.AreEqual(new[] { "s1", "s2" }, data.clearedStageIds);
            CollectionAssert.AreEqual(new[] { "defender", "enforcer" }, data.unlockedClassIds);
            Assert.AreEqual(1, data.classLevels.Count);
            Assert.AreEqual(2, data.classLevels[0].attackLevel);
            // version, 3 bad stage ids, 1 duplicate class, 3 bad class entries
            Assert.AreEqual(8, repairs.Count);
        }

        [Test]
        public void Validate_ValidSaveIsUnchanged()
        {
            var data = SaveDataV2.CreateNew(Now);
            data.coins = 123;
            data.MarkStageCleared("s1");
            data.GetOrCreateClassLevels("enforcer").fireRateLevel = 4;

            Assert.IsEmpty(data.Validate());
            Assert.AreEqual(123, data.coins);
            Assert.AreEqual(4, data.classLevels[0].fireRateLevel);
        }
    }
}
