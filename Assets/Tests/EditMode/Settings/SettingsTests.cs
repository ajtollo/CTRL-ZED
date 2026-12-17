using System;
using System.Collections.Generic;
using CtrlZed.Logic.Meta;
using CtrlZed.Logic.Save;
using CtrlZed.Logic.Settings;
using NUnit.Framework;

namespace CtrlZed.Tests.EditMode.Settings
{
    public class GameSettingsTests
    {
        [Test]
        public void Defaults_AreValid_AndBindEveryAction()
        {
            var s = GameSettings.CreateDefault();
            Assert.IsEmpty(s.Validate());
            Assert.AreEqual(KeyBindings.AllActions.Count, s.keyBindings.Count);
            Assert.AreEqual("Alpha1", KeyBindings.Get(s, InputAction.TabUpgrades));
            Assert.AreEqual("Space", KeyBindings.Get(s, InputAction.Deploy));
            Assert.IsTrue(s.UsesDesktopResolution);
        }

        [Test]
        public void Validate_ClampsOutOfRangeValues()
        {
            var s = GameSettings.CreateDefault();
            s.masterVolume = 140;
            s.musicVolume = -5;
            s.uiScale = 10;
            s.brightness = 999;
            s.startSpeed = 7;
            s.frameRateCap = 75;
            s.resolutionWidth = 1920; s.resolutionHeight = 0;
            s.version = 0;

            var fixes = s.Validate();

            Assert.AreEqual(100, s.masterVolume);
            Assert.AreEqual(0, s.musicVolume);
            Assert.AreEqual(GameSettings.MinUiScale, s.uiScale);
            Assert.AreEqual(GameSettings.MaxBrightness, s.brightness);
            Assert.AreEqual(3, s.startSpeed);
            Assert.AreEqual(60, s.frameRateCap);
            Assert.IsTrue(s.UsesDesktopResolution);
            Assert.AreEqual(GameSettings.CurrentVersion, s.version);
            Assert.AreEqual(8, fixes.Count);
        }

        [Test]
        public void Validate_UpgradesVersion1FullscreenOff_ToWindowed()
        {
            var s = GameSettings.CreateDefault();
            s.version = 1;
            s.fullscreen = false;
            s.windowMode = WindowMode.Borderless;   // what JsonUtility leaves when the field is missing

            s.Validate();

            Assert.AreEqual(WindowMode.Windowed, s.windowMode);
            Assert.IsFalse(s.fullscreen);
            Assert.AreEqual(GameSettings.CurrentVersion, s.version);
        }

        [Test]
        public void Validate_KeepsWindowModeOnCurrentVersion()
        {
            var s = GameSettings.CreateDefault();
            s.windowMode = WindowMode.Fullscreen;
            s.fullscreen = false;   // stale flag must not win once the file is version 2

            s.Validate();

            Assert.AreEqual(WindowMode.Fullscreen, s.windowMode);
            Assert.IsTrue(s.fullscreen);
        }

        [Test]
        public void Validate_FillsBindingsOfAFreshObject_Silently()
        {
            var s = new GameSettings();   // what JsonUtility gives for an old or empty file
            Assert.IsEmpty(s.Validate());
            Assert.AreEqual("R", KeyBindings.Get(s, InputAction.Retreat));
        }

        [Test]
        public void Gains_MultiplyMasterAndChannel()
        {
            var s = GameSettings.CreateDefault();
            s.masterVolume = 50; s.musicVolume = 50; s.sfxVolume = 100;
            Assert.AreEqual(0.25f, s.MusicGain, 1e-5);
            Assert.AreEqual(0.5f, s.SfxGain, 1e-5);
        }

        [Test]
        public void Clone_CopiesBindingsDeeply()
        {
            var s = GameSettings.CreateDefault();
            var copy = s.Clone();
            KeyBindings.TryRebind(copy, InputAction.Retreat, "X", out _);
            Assert.AreEqual("R", KeyBindings.Get(s, InputAction.Retreat));
            Assert.AreEqual("X", KeyBindings.Get(copy, InputAction.Retreat));
        }
    }

    public class KeyBindingsTests
    {
        [Test]
        public void Rebind_ToAFreeKey_Works()
        {
            var s = GameSettings.CreateDefault();
            Assert.AreEqual(RebindResult.Ok, KeyBindings.TryRebind(s, InputAction.BattleSpeed, "Tab", out var conflict));
            Assert.IsNull(conflict);
            Assert.AreEqual("Tab", KeyBindings.Get(s, InputAction.BattleSpeed));
            Assert.AreEqual(InputAction.BattleSpeed, KeyBindings.ActionFor(s, "tab"));
        }

        [Test]
        public void Rebind_ToAKeyInUse_IsRefused_AndNamesTheOwner()
        {
            var s = GameSettings.CreateDefault();
            Assert.AreEqual(RebindResult.InUse, KeyBindings.TryRebind(s, InputAction.Retreat, "Space", out var conflict));
            Assert.AreEqual(InputAction.Deploy, conflict);
            Assert.AreEqual("R", KeyBindings.Get(s, InputAction.Retreat));
        }

        [Test]
        public void Rebind_ToItsOwnKey_IsOk()
        {
            var s = GameSettings.CreateDefault();
            Assert.AreEqual(RebindResult.Ok, KeyBindings.TryRebind(s, InputAction.Retreat, "R", out _));
        }

        [TestCase("Escape")]
        [TestCase("Mouse0")]
        [TestCase("")]
        [TestCase("None")]
        public void Rebind_ToReservedKeys_IsRefused(string key)
        {
            var s = GameSettings.CreateDefault();
            Assert.AreEqual(RebindResult.Reserved, KeyBindings.TryRebind(s, InputAction.Deploy, key, out _));
            Assert.AreEqual("Space", KeyBindings.Get(s, InputAction.Deploy));
        }

        [Test]
        public void ResetToDefaults_UndoesRebinds()
        {
            var s = GameSettings.CreateDefault();
            KeyBindings.TryRebind(s, InputAction.Deploy, "D", out _);
            KeyBindings.ResetToDefaults(s);
            Assert.AreEqual("Space", KeyBindings.Get(s, InputAction.Deploy));
        }

        [Test]
        public void Repair_DropsBadEntries_AndFillsMissingOnes()
        {
            var s = GameSettings.CreateDefault();
            s.keyBindings = new List<KeyBindingEntry>
            {
                new KeyBindingEntry { action = "Deploy", key = "D" },
                new KeyBindingEntry { action = "Deploy", key = "F" },        // second binding
                new KeyBindingEntry { action = "Jump", key = "J" },          // unknown action
                new KeyBindingEntry { action = "Retreat", key = "Escape" },  // reserved
                new KeyBindingEntry { action = "BattleSpeed", key = "D" },   // key in use
                null,
            };
            var fixes = KeyBindings.Repair(s);

            Assert.IsNotEmpty(fixes);
            Assert.AreEqual(KeyBindings.AllActions.Count, s.keyBindings.Count);
            Assert.AreEqual("D", KeyBindings.Get(s, InputAction.Deploy));
            Assert.AreEqual("R", KeyBindings.Get(s, InputAction.Retreat));
            Assert.AreEqual("S", KeyBindings.Get(s, InputAction.BattleSpeed));
        }

        [Test]
        public void Repair_ResetsAll_WhenAMissingActionsDefaultIsTaken()
        {
            var s = GameSettings.CreateDefault();
            KeyBindings.TryRebind(s, InputAction.Deploy, "D", out _);
            KeyBindings.TryRebind(s, InputAction.BattleSpeed, "Space", out _);
            s.keyBindings.RemoveAll(b => b.action == "Deploy");   // Deploy's default (Space) is now BattleSpeed's

            KeyBindings.Repair(s);

            Assert.AreEqual("Space", KeyBindings.Get(s, InputAction.Deploy));
            Assert.AreEqual("S", KeyBindings.Get(s, InputAction.BattleSpeed));
        }

        [TestCase("Alpha1", "1")]
        [TestCase("Keypad3", "NUM 3")]
        [TestCase("Space", "SPACE")]
        [TestCase("Return", "ENTER")]
        [TestCase("q", "Q")]
        [TestCase(null, "—")]
        public void Label_IsShortAndReadable(string key, string expected) =>
            Assert.AreEqual(expected, KeyBindings.Label(key));
    }

    public class SaveTransferTests
    {
        /// <summary>Stands in for JsonUtility: hands out a token per save and gives the same object back.</summary>
        private sealed class FakeSerializer : ISaveSerializer
        {
            private readonly Dictionary<string, SaveDataV2> _saves = new Dictionary<string, SaveDataV2>();
            public string Serialize(SaveDataV2 data)
            {
                string token = "{\"save\":" + _saves.Count + ",\"coins\":" + data.coins + "}";
                _saves[token] = data;
                return token;
            }
            public SaveDataV2 Deserialize(string text) => _saves.TryGetValue(text, out var d) ? d : null;
        }

        private static readonly DateTime Now = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);

        private static SaveDataV2 NewSave()
        {
            var data = Profile.NewSave(GameCatalog.CreateDefault(), new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
            data.coins = 1234;
            return data;
        }

        [Test]
        public void RoundTrip_GivesTheSaveBack_WithLastSaveSetToNow()
        {
            var ser = new FakeSerializer();
            var save = NewSave();
            string code = SaveTransfer.Export(save, ser);

            StringAssert.StartsWith(SaveTransfer.Header, code);
            Assert.AreEqual(SaveImportResult.Ok, SaveTransfer.Import(code, ser, Now, out var data));
            Assert.AreEqual(1234, data.coins);
            Assert.AreEqual(Now.Ticks, data.lastSaveUtcTicks);
        }

        [Test]
        public void Import_IgnoresLineBreaksAddedWhenCopying()
        {
            var ser = new FakeSerializer();
            string code = SaveTransfer.Export(NewSave(), ser);
            string wrapped = "  " + code.Substring(0, 12) + "\r\n" + code.Substring(12) + "\n";
            Assert.AreEqual(SaveImportResult.Ok, SaveTransfer.Import(wrapped, ser, Now, out _));
        }

        [Test]
        public void Import_RejectsEmptyForeignAndDamagedText()
        {
            var ser = new FakeSerializer();
            string code = SaveTransfer.Export(NewSave(), ser);

            Assert.AreEqual(SaveImportResult.Empty, SaveTransfer.Import("   ", ser, Now, out _));
            Assert.AreEqual(SaveImportResult.NotASave, SaveTransfer.Import("hello world", ser, Now, out _));
            Assert.AreEqual(SaveImportResult.Damaged, SaveTransfer.Import(code.Substring(0, code.Length - 15), ser, Now, out _));
            Assert.AreEqual(SaveImportResult.Damaged, SaveTransfer.Import(SaveTransfer.Header + "!!!.00000000", ser, Now, out _));

            // Change one character of the payload: the checksum no longer matches.
            int i = SaveTransfer.Header.Length + 2;
            char swapped = code[i] == 'A' ? 'B' : 'A';
            string edited = code.Substring(0, i) + swapped + code.Substring(i + 1);
            Assert.AreEqual(SaveImportResult.Damaged, SaveTransfer.Import(edited, ser, Now, out var data));
            Assert.IsNull(data);
        }

        [Test]
        public void Import_RejectsSavesFromANewerVersion()
        {
            var ser = new FakeSerializer();
            var save = NewSave();
            save.version = SaveDataV2.CurrentVersion + 1;
            Assert.AreEqual(SaveImportResult.TooNew, SaveTransfer.Import(SaveTransfer.Export(save, ser), ser, Now, out _));
        }

        [Test]
        public void Import_ReportsUnreadableSaves()
        {
            var ser = new FakeSerializer();
            string code = SaveTransfer.Export(NewSave(), ser);
            Assert.AreEqual(SaveImportResult.Unreadable, SaveTransfer.Import(code, new FakeSerializer(), Now, out _));
        }

        [Test]
        public void EveryResult_HasASentence()
        {
            foreach (SaveImportResult r in Enum.GetValues(typeof(SaveImportResult)))
                Assert.IsNotEmpty(SaveTransfer.Describe(r));
        }
    }

    public class ResetIntrosTests
    {
        [Test]
        public void ResetIntros_ClearsSeenIntros()
        {
            var catalog = GameCatalog.CreateDefault();
            var p = new Profile(catalog, Profile.NewSave(catalog, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)));
            p.MarkIntroSeen("tab.squad");
            p.MarkIntroSeen("tab.os");

            Assert.AreEqual(2, p.ResetIntros());
            Assert.IsFalse(p.HasSeenIntro("tab.squad"));
            Assert.AreEqual(0, p.ResetIntros());
        }
    }
}
