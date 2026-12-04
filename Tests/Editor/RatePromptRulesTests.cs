using System;
using NUnit.Framework;
using UnityEngine;

namespace Wagenheimer.RateControl.Tests
{
    public sealed class RatePromptRulesTests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);
        private RateConfig _cfg;

        [SetUp]
        public void SetUp()
        {
            _cfg = ScriptableObject.CreateInstance<RateConfig>();
            _cfg.EventsPerPrompt = 10;
            _cfg.StartsBeforeFirstPrompt = 3;
            _cfg.StartsBeforeSubsequentPrompts = 8;
            _cfg.RemindLaterCooldownDays = 3;
            _cfg.RequireEventBeforePrompt = true;
        }

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(_cfg);

        private static RateSession Session(bool eventLogged = false) => new RateSession { PositiveEventLogged = eventLogged };

        [Test]
        public void StartThresholdAlone_DoesNotQueueAtLaunch()
        {
            var s = new RateState { StartCount = 3 };

            Assert.That(RatePromptRules.WhyNotQueue(s, _cfg, Session(), Now), Does.Contain("waiting for a LogEvent"));
        }

        [Test]
        public void StartThresholdPlusEventInSession_Queues()
        {
            var s = new RateState { StartCount = 3, EventCount = 1 };

            Assert.That(RatePromptRules.WhyNotQueue(s, _cfg, Session(eventLogged: true), Now), Is.Null);
        }

        [Test]
        public void StartThresholdAlone_QueuesWhenEventNotRequired()
        {
            _cfg.RequireEventBeforePrompt = false;
            var s = new RateState { StartCount = 3 };

            Assert.That(RatePromptRules.WhyNotQueue(s, _cfg, Session(), Now), Is.Null);
        }

        [Test]
        public void EventWindowCompletedInSession_Queues()
        {
            var s = new RateState { StartCount = 1, EventCount = 10 };

            Assert.That(RatePromptRules.WhyNotQueue(s, _cfg, Session(eventLogged: true), Now), Is.Null);
        }

        [Test]
        public void EventCountAlreadyMultipleAtLaunch_DoesNotQueueAgain()
        {
            var s = new RateState { StartCount = 1, EventCount = 10, ShowCount = 1 };

            Assert.That(RatePromptRules.WhyNotQueue(s, _cfg, Session(), Now), Is.Not.Null);
        }

        [Test]
        public void SubsequentPrompt_UsesSubsequentStartThreshold()
        {
            var s = new RateState { StartCount = 3, ShowCount = 1, EventCount = 11 };

            Assert.That(RatePromptRules.WhyNotQueue(s, _cfg, Session(eventLogged: true), Now), Does.Contain("starts 3/8"));
        }

        [Test]
        public void DontAsk_NeverQueues()
        {
            var s = new RateState { StartCount = 50, EventCount = 10, DontAsk = true };

            Assert.That(RatePromptRules.WhyNotQueue(s, _cfg, Session(eventLogged: true), Now), Does.Contain("rated or declined"));
        }

        [Test]
        public void RemindLaterCooldown_BlocksUntilItExpires()
        {
            var s = RatePromptRules.WithAction(new RateState { StartCount = 5 }, RateUserAction.RemindLater, "1.0", 3, Now);

            Assert.That(RatePromptRules.InRemindCooldown(s, Now.AddDays(2)), Is.True);
            Assert.That(RatePromptRules.InRemindCooldown(s, Now.AddDays(3).AddMinutes(1)), Is.False);
        }

        [Test]
        public void CrashedPreviousSession_SuppressesQueueAndShow()
        {
            var s = new RateState { StartCount = 3, EventCount = 10 };
            var session = new RateSession { PositiveEventLogged = true, SuppressedReason = "crash" };

            Assert.That(RatePromptRules.WhyNotQueue(s, _cfg, session, Now), Is.EqualTo("crash"));
            Assert.That(RatePromptRules.WhyNotShowQueued(s, session, Now), Is.EqualTo("crash"));
        }

        [Test]
        public void Setback_HoldsQueuedPromptUntilNextPositiveMoment()
        {
            var session = new RateSession { PositiveEventLogged = true, LastMomentWasSetback = true };

            Assert.That(RatePromptRules.WhyNotShowQueued(new RateState(), session, Now), Does.Contain("setback"));
            session.LastMomentWasSetback = false;
            Assert.That(RatePromptRules.WhyNotShowQueued(new RateState(), session, Now), Is.Null);
        }

        [Test]
        public void Shown_ResetsStartsAndCountsShow_WithoutMutatingInput()
        {
            var before = new RateState { StartCount = 4, ShowCount = 0 };

            var after = RatePromptRules.WithShown(before, Now);

            Assert.That(after.StartCount, Is.Zero);
            Assert.That(after.ShowCount, Is.EqualTo(1));
            Assert.That(after.LastShownUtc, Is.Not.Empty);
            Assert.That(before.StartCount, Is.EqualTo(4), "rules must return a copy");
        }

        [Test]
        public void RateNow_SetsDontAskAndRememberVersion()
        {
            var s = RatePromptRules.WithAction(new RateState(), RateUserAction.RateNow, "2.3.0", 3, Now);

            Assert.That(s.DontAsk, Is.True);
            Assert.That(s.LastVersionRated, Is.EqualTo("2.3.0"));
        }

        [Test]
        public void NewVersion_ResetsDontAsk_SameVersionKeepsIt()
        {
            var rated = new RateState { DontAsk = true, LastVersionRated = "1.0" };

            Assert.That(RatePromptRules.WithVersion(rated, "1.0", Now).DontAsk, Is.True);
            Assert.That(RatePromptRules.WithVersion(rated, "1.1", Now).DontAsk, Is.False);
        }

        [Test]
        public void SessionOpen_IsUnchangedObjectWhenAlreadyInThatState()
        {
            var s = new RateState { SessionOpen = true };

            Assert.That(RatePromptRules.WithSessionOpen(s, true, Now), Is.SameAs(s));
            Assert.That(RatePromptRules.WithSessionOpen(s, false, Now).SessionOpen, Is.False);
        }
    }
}
