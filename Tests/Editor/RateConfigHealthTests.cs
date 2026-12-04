using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Wagenheimer.RateControl.Editor;

namespace Wagenheimer.RateControl.Tests
{
    public sealed class RateConfigHealthTests
    {
        private RateConfig _cfg;

        [SetUp]
        public void SetUp() => _cfg = ScriptableObject.CreateInstance<RateConfig>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_cfg);

        private HealthIssue Find(string titlePart, BuildTarget target = BuildTarget.Android) =>
            RateConfigHealth.Check(_cfg, target).FirstOrDefault(i => i.Title.Contains(titlePart));

        [Test]
        public void IosIdWithPrefix_IsAnError_AndTheFixKeepsTheNumber()
        {
            _cfg.iOSAppId = "id1519807666";

            var issue = Find("iOS App Id is not a number");

            Assert.That(issue, Is.Not.Null);
            Assert.That(issue.Severity, Is.EqualTo(HealthSeverity.Error));
            issue.Fix(_cfg);
            Assert.That(_cfg.iOSAppId, Is.EqualTo("1519807666"));
        }

        [Test]
        public void EmptyIosId_IsAnErrorOnlyWhenIosIsTheActiveTarget()
        {
            _cfg.iOSAppId = "";

            Assert.That(Find("iOS App Id is empty", BuildTarget.iOS).Severity, Is.EqualTo(HealthSeverity.Error));
            Assert.That(Find("iOS App Id is empty", BuildTarget.Android).Severity, Is.EqualTo(HealthSeverity.Info));
        }

        [Test]
        public void MacAppStoreWithoutId_OffersToCopyTheIosId()
        {
            _cfg.MacOs = MacOsChannel.MacAppStore;
            _cfg.iOSAppId = "1519807666";
            _cfg.MacAppStoreId = "";

            var issue = Find("Mac App Store Id is empty", BuildTarget.StandaloneOSX);

            Assert.That(issue.Severity, Is.EqualTo(HealthSeverity.Error));
            issue.Fix(_cfg);
            Assert.That(_cfg.MacAppStoreId, Is.EqualTo("1519807666"));
        }

        [Test]
        public void ChannelNoneOnActiveDesktopTarget_Warns_ButNotOnOtherTargets()
        {
            _cfg.Windows = StandaloneChannel.None;

            Assert.That(Find("Rating is off on Windows", BuildTarget.StandaloneWindows64), Is.Not.Null);
            Assert.That(Find("Rating is off on Windows", BuildTarget.Android), Is.Null);
        }

        [Test]
        public void SteamSlugPastedAsUrl_IsFixedToTheSlug()
        {
            _cfg.MoreGamesSteamDeveloperSlug = "https://store.steampowered.com/developer/greensaucegames/";

            var issue = Find("Steam developer slug looks like a URL");

            issue.Fix(_cfg);
            Assert.That(_cfg.MoreGamesSteamDeveloperSlug, Is.EqualTo("greensaucegames"));
        }

        [Test]
        public void WaitForGoodMomentOff_IsAWarningWithATurnOnFix()
        {
            _cfg.RequireEventBeforePrompt = false;

            var issue = Find("right after launch");

            Assert.That(issue.Severity, Is.EqualTo(HealthSeverity.Warning));
            issue.Fix(_cfg);
            Assert.That(_cfg.RequireEventBeforePrompt, Is.True);
        }

        [Test]
        public void DefaultTimingSettings_RaiseNoTimingProblems()
        {
            var timing = RateConfigHealth.Check(_cfg, BuildTarget.Android)
                .Where(i => i.Area == HealthArea.Timing && i.Severity != HealthSeverity.Info);

            Assert.That(timing, Is.Empty);
        }

        [Test]
        public void MoreGamesUsedOn_FollowsTheChannels()
        {
            _cfg.Windows = StandaloneChannel.Steam;
            _cfg.Linux = StandaloneChannel.Steam;
            _cfg.MacOs = MacOsChannel.MacAppStore;
            _cfg.iOSAppId = "";

            Assert.That(RateConfigHealth.MoreGamesUsedOn(_cfg, RateConfigHealth.MoreGamesStore.Steam, BuildTarget.Android), Is.EqualTo("Windows, Linux"));
            Assert.That(RateConfigHealth.MoreGamesUsedOn(_cfg, RateConfigHealth.MoreGamesStore.AppStore, BuildTarget.Android), Is.EqualTo("Mac App Store"));
            Assert.That(RateConfigHealth.MoreGamesUsedOn(_cfg, RateConfigHealth.MoreGamesStore.MacGameStore, BuildTarget.Android), Is.Null);
        }

        [Test]
        public void Describe_SteamWithId_IsReadyAndOpensTheReviewsPage()
        {
            _cfg.Windows = StandaloneChannel.Steam;
            _cfg.SteamAppId = "1199780";

            var s = RateConfigHealth.Describe(_cfg, StorePlatform.Windows);

            Assert.That(s.Ready, Is.True);
            Assert.That(s.ReviewUrl, Does.Contain("/app/1199780/reviews"));
        }
    }
}
