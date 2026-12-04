using NUnit.Framework;
using UnityEngine;
using Wagenheimer.RateControl.Editor.Migration;

namespace Wagenheimer.RateControl.Tests
{
    public sealed class RateStateTests
    {
        private const string Prefix = "RateControl.Tests.State";

        [TearDown]
        public void TearDown()
        {
            RateStateStore.Delete(Prefix);
            PlayerPrefs.DeleteKey($"{Prefix}.LegacyImported");
        }

        [Test]
        public void Json_RoundTrips()
        {
            var s = new RateState { EventCount = 7, StartCount = 2, ShowCount = 1, DontAsk = true, LastVersionRated = "1.2" };

            var back = RateState.FromJson(s.ToJson());

            Assert.That(back.EventCount, Is.EqualTo(7));
            Assert.That(back.DontAsk, Is.True);
            Assert.That(back.LastVersionRated, Is.EqualTo("1.2"));
            Assert.That(back.Schema, Is.EqualTo(RateState.CurrentSchema));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("not json")]
        public void FromJson_InvalidInput_ReturnsNull(string json)
        {
            Assert.That(RateState.FromJson(json), Is.Null);
        }

        [Test]
        public void Merge_KeepsEveryDecision()
        {
            var device = new RateState { EventCount = 3, ShowCount = 1, RemindLaterUntil = "2026-12-01T00:00:00.0000000Z", UpdatedUtc = "2026-12-02T00:00:00.0000000Z" };
            var cloud = new RateState { EventCount = 9, DontAsk = true, LastVersionRated = "1.0", RemindLaterUntil = "2026-12-05T00:00:00.0000000Z", UpdatedUtc = "2026-12-01T00:00:00.0000000Z" };

            var merged = RateState.Merge(device, cloud);

            Assert.That(merged.EventCount, Is.EqualTo(9));
            Assert.That(merged.ShowCount, Is.EqualTo(1));
            Assert.That(merged.DontAsk, Is.True);
            Assert.That(merged.LastVersionRated, Is.EqualTo("1.0"));
            Assert.That(merged.RemindLaterUntil, Does.StartWith("2026-12-05"));
        }

        [Test]
        public void Store_SavesAsSingleJsonValue()
        {
            RateStateStore.Save(Prefix, new RateState { EventCount = 4 });

            Assert.That(PlayerPrefs.GetString(RateStateStore.StateKey(Prefix)), Does.Contain("\"EventCount\":4"));
            Assert.That(RateStateStore.Load(Prefix).EventCount, Is.EqualTo(4));
        }

        [Test]
        public void Store_ReadsThePerKeyFormatOfOlderVersions()
        {
            PlayerPrefs.SetInt($"{Prefix}.EventCount", 12);
            PlayerPrefs.SetInt($"{Prefix}.DontAsk", 1);
            PlayerPrefs.SetString($"{Prefix}.LastVersion", "0.9");

            var s = RateStateStore.Load(Prefix);

            Assert.That(s.EventCount, Is.EqualTo(12));
            Assert.That(s.DontAsk, Is.True);
            Assert.That(s.LastVersionRated, Is.EqualTo("0.9"));
        }

        [Test]
        public void Store_Update_ChangesAndSaves()
        {
            RateStateStore.Update(Prefix, s => { var n = s.Clone(); n.StartCount = 5; return n; });

            Assert.That(RateStateStore.Load(Prefix).StartCount, Is.EqualTo(5));
        }

        [Test]
        public void Migration_ReadsCamelCaseLegacyFieldsAndLevelsToShow()
        {
            const string yaml =
                "MonoBehaviour:\n" +
                "  eventsToShow: 10\n" +
                "  startsToShowSubsequentTimes: 8\n" +
                "  levelsToIgnore: []\n" +
                "  levelsToShow:\n" +
                "  - level\n" +
                "  steamLink: \n";

            var hit = new RateYamlAssets.ComponentHit { Fields = RateYamlAssets.ParseFields(yaml) };

            Assert.That(hit.Fields["EventsToShow"], Is.EqualTo("10"));
            Assert.That(hit.Fields["StartsToShowSubsequentTimes"], Is.EqualTo("8"));
            Assert.That(hit.ListField("LevelsToShow"), Is.EqualTo(new[] { "level" }));
            Assert.That(hit.ListField("LevelsToIgnore"), Is.Empty);
        }
    }
}
