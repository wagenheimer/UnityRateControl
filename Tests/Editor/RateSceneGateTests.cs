using NUnit.Framework;
using UnityEngine;
using Wagenheimer.RateControl.Editor;

namespace Wagenheimer.RateControl.Tests
{
    public sealed class RateSceneGateTests
    {
        private RateConfig _cfg;

        [SetUp]
        public void SetUp() => _cfg = ScriptableObject.CreateInstance<RateConfig>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_cfg);

        [TestCase("mainmenu")]
        [TestCase("MainMenu")]
        [TestCase("splash")]
        [TestCase("preloading")]
        [TestCase("loading")]
        [TestCase("publishersplash")]
        [TestCase("TitleScreen")]
        public void StartupScreens_AreNeverAllowed(string scene)
        {
            Assert.That(_cfg.IsSceneAllowed(scene, 5, out var reason), Is.False);
            Assert.That(reason, Does.Contain("startup"));
        }

        [Test]
        public void FirstBuildScene_IsNeverAllowed_EvenWhenWhitelisted()
        {
            _cfg.AllowedScenes.Add("school");

            Assert.That(_cfg.IsSceneAllowed("school", 0, out _), Is.False);
        }

        [Test]
        public void HubScene_IsAllowedByDefault()
        {
            Assert.That(_cfg.IsSceneAllowed("school", 9, out _), Is.True);
        }

        [Test]
        public void AllowedScenes_RestrictToTheList_CaseInsensitive()
        {
            _cfg.AllowedScenes.Add("School");

            Assert.That(_cfg.IsSceneAllowed("school", 9, out _), Is.True);
            Assert.That(_cfg.IsSceneAllowed("level", 6, out var reason), Is.False);
            Assert.That(reason, Does.Contain("not in Allowed Scenes"));
        }

        [Test]
        public void BlacklistedScene_IsBlocked()
        {
            _cfg.BlacklistedScenes.Add("level");

            Assert.That(_cfg.IsSceneAllowed("level", 6, out var reason), Is.False);
            Assert.That(reason, Does.Contain("Blacklisted"));
        }

        [Test]
        public void StartupRuleOff_AllowsMenuUnlessListed()
        {
            _cfg.NeverPromptOnStartupScreens = false;

            Assert.That(_cfg.IsSceneAllowed("mainmenu", 3, out _), Is.True);
        }

        [TestCase("mainmenu", "NeverPrompt")]
        [TestCase("credits", "NeverPrompt")]
        [TestCase("level", "Gameplay")]
        [TestCase("jigsaw2", "Gameplay")]
        [TestCase("hoscene3", "Gameplay")]
        [TestCase("school", "Hub")]
        [TestCase("worldmap", "Hub")]
        [TestCase("forest", "Neutral")]
        public void Advisor_ClassifiesSceneNames(string scene, string expectedRole)
        {
            Assert.That(RateSceneAdvisor.Classify(scene).role.ToString(), Is.EqualTo(expectedRole));
        }
    }
}
