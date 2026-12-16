using System;
using CtrlZed.Logic.Save;
using NUnit.Framework;

namespace CtrlZed.Tests.Save
{
    public class SaveMigrationTests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 17, 10, 30, 0, DateTimeKind.Utc);

        // Shape of the old SaveData as written by JsonUtility.ToJson(data, true).
        // Note the nested "resources" object and character "baseData" references.
        private const string LegacyJson = @"{
    ""playerData"": {
        ""completedTutorial"": true,
        ""maxTeam"": 2,
        ""maxLevel"": 10,
        ""coinsPerExp"": 2.0,
        ""healthPerCoin"": 0.0,
        ""level"": 3,
        ""currentExp"": 40,
        ""currentHealth"": 250.0,
        ""resources"": {
            ""food"": 10,
            ""technology"": 5,
            ""energy"": 0,
            ""intelligence"": 2,
            ""coins"": 999
        },
        ""chargedDrives"": 0,
        ""usableDrives"": 50,
        ""coins"": 20000
    },
    ""ownedCharacters"": [
        {
            ""id"": ""abc"",
            ""baseData"": {
                ""instanceID"": 12345
            },
            ""level"": 1,
            ""coins"": 7
        }
    ],
    ""teams"": [],
    ""antiVirusLevel"": 0,
    ""clearedLevelIDs"": [
        ""Level_1""
    ]
}";

        [Test]
        public void DetectVersion_V2Json_Returns2()
        {
            Assert.AreEqual(2, SaveMigration.DetectVersion("{\n    \"version\": 2,\n    \"coins\": 50\n}"));
            Assert.AreEqual(2, SaveMigration.DetectVersion("{\"coins\":5,\"version\":2}"));
        }

        [Test]
        public void DetectVersion_LegacyJson_Returns1()
        {
            Assert.AreEqual(1, SaveMigration.DetectVersion(LegacyJson));
        }

        [Test]
        public void DetectVersion_IgnoresNestedOrQuotedVersion()
        {
            Assert.AreEqual(1, SaveMigration.DetectVersion("{\"playerData\":{\"version\":2}}"));
            Assert.AreEqual(1, SaveMigration.DetectVersion("{\"note\":\"\\\"version\\\": 2\"}"));
        }

        [Test]
        public void DetectVersion_EmptyOrGarbage_Returns1()
        {
            Assert.AreEqual(1, SaveMigration.DetectVersion(null));
            Assert.AreEqual(1, SaveMigration.DetectVersion(""));
            Assert.AreEqual(1, SaveMigration.DetectVersion("not json"));
            Assert.AreEqual(1, SaveMigration.DetectVersion("{\"version\": \"two\"}"));
            Assert.AreEqual(1, SaveMigration.DetectVersion("{\"version\": 1}"));
        }

        [Test]
        public void DetectVersion_FutureVersion_IsReported()
        {
            Assert.AreEqual(3, SaveMigration.DetectVersion("{\"version\": 3}"));
        }

        [Test]
        public void ExtractLegacyCoins_ReadsPlayerDataCoinsOnly()
        {
            Assert.AreEqual(20000, SaveMigration.ExtractLegacyCoins(LegacyJson));
        }

        [Test]
        public void ExtractLegacyCoins_MissingCoins_Returns0()
        {
            Assert.AreEqual(0, SaveMigration.ExtractLegacyCoins("{\"playerData\":{\"level\":3},\"coins\":500}"));
            Assert.AreEqual(0, SaveMigration.ExtractLegacyCoins("{\"teams\":[]}"));
            Assert.AreEqual(0, SaveMigration.ExtractLegacyCoins("{\"playerData\":null}"));
            Assert.AreEqual(0, SaveMigration.ExtractLegacyCoins(""));
            Assert.AreEqual(0, SaveMigration.ExtractLegacyCoins(null));
        }

        [Test]
        public void ExtractLegacyCoins_NegativeClampedTo0()
        {
            Assert.AreEqual(0, SaveMigration.ExtractLegacyCoins("{\"playerData\":{\"coins\":-50}}"));
        }

        [Test]
        public void FromLegacy_CarriesCoinsOnly()
        {
            var data = SaveMigration.FromLegacy(20000, Now);

            Assert.AreEqual(2, data.version);
            Assert.AreEqual(20000, data.coins);
            Assert.AreEqual(0, data.drives);
            CollectionAssert.AreEqual(new[] { "defender", "enforcer" }, data.unlockedClassIds);
            Assert.IsEmpty(data.clearedStageIds);
            Assert.IsEmpty(data.classLevels);
            Assert.AreEqual(Now.Ticks, data.lastSaveUtcTicks);
            Assert.IsEmpty(data.Validate());
        }

        [Test]
        public void FromLegacy_NegativeCoins_Clamped()
        {
            Assert.AreEqual(0, SaveMigration.FromLegacy(-1, Now).coins);
        }

        [Test]
        public void FromLegacyJson_RealisticSave_KeepsCoinsAndDropsEverythingElse()
        {
            var data = SaveMigration.FromLegacyJson(LegacyJson, Now);

            Assert.AreEqual(20000, data.coins);
            Assert.AreEqual(0, data.drives);
            Assert.IsEmpty(data.clearedStageIds, "legacy level clears are not carried over");
            CollectionAssert.AreEqual(new[] { "defender", "enforcer" }, data.unlockedClassIds);
        }
    }
}
