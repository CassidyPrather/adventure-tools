using System.Linq;
using NUnit.Framework;
using Wirenook.AdventureTools.Core;

namespace Wirenook.AdventureTools.Tests
{
    public class PresenceModelTests
    {
        private static PresencePreset Named(string label)
        {
            foreach (var preset in PresenceModel.Presets)
                if (preset.Label == label)
                    return preset;
            Assert.Fail("No preset is called " + label + ".");
            return default;
        }

        private static PresenceSettings Tragedian(string preset, bool toAudience = false, bool unseen = false) =>
            new PresenceSettings(PresenceRole.Tragedian, Named(preset).Shown, Named(preset).Heard, toAudience, unseen);

        private static PresenceSettings Audience(Reach shown = Reach.Backstage, Reach heard = Reach.Backstage, bool unseen = false) =>
            new PresenceSettings(PresenceRole.Audience, shown, heard, false, unseen);

        private static readonly Viewer Watching = new Viewer(false, true, false, seesAudience: true);
        private static readonly Viewer NotWatching = new Viewer(false, true, false, seesAudience: false);

        [Test]
        public void TheWearerAndTheBackstageAlwaysSeeAndHearATragedian()
        {
            foreach (var preset in PresenceModel.Presets)
                foreach (var unseen in new[] { false, true })
                    foreach (var viewer in new[] { Viewer.Self, Watching, NotWatching, new Viewer(false, true, true) })
                    {
                        var settings = Tragedian(preset.Label, unseen: unseen);
                        Assert.IsTrue(PresenceModel.Seen(settings, viewer), settings + ": " + viewer + " sees");
                        Assert.IsTrue(PresenceModel.Audible(settings, viewer), settings + ": " + viewer + " hears");
                    }
        }

        [Test]
        public void ATragedianLoadsBackstageWhereTheAudienceDoesNotSeeThem()
        {
            var backstage = Tragedian("Backstage");
            foreach (var outsider in new[] { Viewer.Stranger, Viewer.Marked, Viewer.InTheAudience })
            {
                Assert.IsFalse(PresenceModel.Seen(backstage, outsider), outsider + " sees nothing");
                Assert.IsFalse(PresenceModel.Audible(backstage, outsider), outsider + " hears nothing");
            }

            Assert.IsTrue(PresenceModel.Spectral(backstage, Watching));
            Assert.IsTrue(PresenceModel.Spectral(backstage, Viewer.Self));
        }

        [Test]
        public void SeenByTheAudienceLetsTheAudienceInAsBackstage()
        {
            var backstage = Tragedian("Backstage", toAudience: true);
            Assert.IsTrue(PresenceModel.Seen(backstage, Viewer.InTheAudience));
            Assert.IsTrue(PresenceModel.Audible(backstage, Viewer.InTheAudience));
            Assert.IsTrue(PresenceModel.Spectral(backstage, Viewer.InTheAudience), "the audience sees the spectre: the players do not see this");
            Assert.IsFalse(PresenceModel.Seen(backstage, Viewer.Stranger));
            Assert.IsFalse(PresenceModel.Seen(Tragedian("Backstage", true, true), Viewer.InTheAudience), "invisible is invisible to the audience too");
        }

        [Test]
        public void SpeakingToTheChosenDoesNotSilenceATragedianForTheAudience()
        {
            foreach (var label in new[] { "Whisper", "Appear" })
            {
                var settings = Tragedian(label);
                Assert.IsTrue(PresenceModel.Audible(settings, Viewer.InTheAudience), label + ": the audience hears it");
                Assert.IsTrue(PresenceModel.Audible(settings, NotWatching), label + ": backstage hears it");
                Assert.IsFalse(PresenceModel.Audible(settings, Viewer.Stranger), label + ": a player not chosen does not");
                Assert.IsTrue(PresenceModel.Audible(settings, Viewer.Marked), label + ": the chosen do");
            }

            Assert.AreEqual(Toward.Yes, PresenceModel.HeardByAudience(Tragedian("Whisper")));
            Assert.AreEqual(Toward.No, PresenceModel.HeardByAudience(Tragedian("Backstage")));
        }

        [Test]
        public void TheAudienceSeesItselfAndIsNotSeenByPlayers()
        {
            var watcher = Audience();
            Assert.IsTrue(PresenceModel.Seen(watcher, Viewer.InTheAudience));
            Assert.IsTrue(PresenceModel.Audible(watcher, Viewer.InTheAudience));
            Assert.IsTrue(PresenceModel.Seen(watcher, Watching), "tragedians see the audience as they load");
            Assert.IsFalse(PresenceModel.Seen(watcher, NotWatching), "unless they turn it off");
            Assert.IsFalse(PresenceModel.Audible(watcher, NotWatching));
            Assert.IsFalse(PresenceModel.Seen(watcher, Viewer.Stranger));
            Assert.IsFalse(PresenceModel.Audible(watcher, Viewer.Stranger));
            Assert.IsTrue(PresenceModel.Spectral(watcher, Viewer.InTheAudience));
            Assert.IsTrue(PresenceModel.Seen(Audience(Reach.Everyone), Viewer.Stranger), "shown to everyone");
            Assert.IsTrue(PresenceModel.Seen(Audience(Reach.Everyone), NotWatching));
        }

        [Test]
        public void ShownToTheChosenIsAnApparitionToTheirOwnSide()
        {
            var appear = Tragedian("Appear");
            Assert.AreEqual(0.5f, PresenceModel.SpectralLevel(appear, Watching), "partly there: whole, not see-through");
            Assert.AreEqual(0.5f, PresenceModel.SpectralLevel(appear, Viewer.Self));
            Assert.AreEqual(1f, PresenceModel.SpectralLevel(Tragedian("Backstage"), Watching), "hidden from everyone: a spectre");
            Assert.AreEqual(0f, PresenceModel.SpectralLevel(Tragedian("Everyone"), Watching));
            Assert.AreEqual(0.5f, PresenceModel.SpectralLevel(appear, Viewer.Marked));
            Assert.IsFalse(PresenceModel.Seen(appear, Viewer.Stranger));
        }

        [Test]
        public void AnApparitionIsForTheChosenAndTheirOwnSide()
        {
            Assert.IsTrue(PresenceModel.Apparent(Tragedian("Narrate"), Viewer.Marked) == false, "they do not see the wearer at all");
            Assert.IsFalse(PresenceModel.Apparent(Tragedian("Appear", unseen: true), Viewer.Marked), "invisible is invisible");
            Assert.IsFalse(PresenceModel.Apparent(Tragedian("Appear"), Viewer.Stranger));
            Assert.IsTrue(PresenceModel.Apparent(new PresenceSettings(PresenceRole.Tragedian, Reach.Everyone, Reach.Chosen), Viewer.Marked),
                "heard by the chosen alone, while everyone sees");
            Assert.LessOrEqual(PresenceModel.ApparitionLight, 0.5f, "over a half the shader leaves pixels out");
        }

        [Test]
        public void ASpectreIsOnlyEverSeenByThoseWhoSeeTheWearer()
        {
            foreach (var role in new[] { PresenceRole.Tragedian, PresenceRole.Audience })
                foreach (var shown in PresenceModel.Reaches(role))
                    foreach (var viewer in Viewer.All())
                    {
                        var settings = new PresenceSettings(role, shown, Reach.Everyone);
                        if (PresenceModel.SpectralLevel(settings, viewer) > 0f)
                            Assert.IsTrue(PresenceModel.Drawn(settings, viewer), settings + ", " + viewer);
                    }
        }

        [Test]
        public void ASettingSurvivesItsTwoBits()
        {
            foreach (Reach reach in System.Enum.GetValues(typeof(Reach)))
                Assert.AreEqual(reach, PresenceModel.FromBits(PresenceModel.Few(reach), PresenceModel.WithChosen(reach)));
            Assert.AreEqual(Reach.Everyone, PresenceModel.FromBits(false, true), "the second bit means nothing without the first");
        }

        [Test]
        public void EveryPresetIsFoundByItsSettings()
        {
            for (var index = 0; index < PresenceModel.Presets.Count; index++)
                Assert.AreEqual(index + 1, PresenceModel.PresetFor(PresenceModel.Presets[index].Shown, PresenceModel.Presets[index].Heard));
            Assert.AreEqual(0, PresenceModel.PresetFor(Reach.Everyone, Reach.Backstage), "seen and not heard is no preset");
        }

        [Test]
        public void NobodyIsKeptShownToEveryone()
        {
            foreach (var role in new[] { PresenceRole.Tragedian, PresenceRole.Audience })
                foreach (var shown in PresenceModel.Reaches(role))
                    foreach (var heard in PresenceModel.Reaches(role))
                    {
                        var kept = PresenceModel.Kept(shown, heard, Reach.Backstage, Reach.Backstage);
                        if (shown == Reach.Everyone)
                            Assert.AreEqual((Reach.Backstage, Reach.Backstage), kept, role + ": shown to everyone loads as built");
                        else
                            Assert.AreEqual((shown, heard), kept, role + ": the rest load as they were left");
                    }
        }

        [Test]
        public void TheBeaconsSayWhatTheRuleDecides()
        {
            foreach (var role in new[] { PresenceRole.Tragedian, PresenceRole.Audience })
                foreach (var shown in PresenceModel.Reaches(role))
                    foreach (var heard in PresenceModel.Reaches(role))
                        foreach (var toAudience in new[] { false, true })
                            foreach (var unseen in new[] { false, true })
                                foreach (var sees in new[] { false, true })
                                {
                                    var settings = new PresenceSettings(role, shown, heard, toAudience, unseen);
                                    var who = PresenceModel.WhoLevel(settings, sees);
                                    var heardLevel = PresenceModel.HeardLevel(settings);
                                    Assert.That(who, Is.InRange(1, PresenceModel.WhoLevels));
                                    Assert.That(heardLevel, Is.InRange(1, PresenceModel.HeardLevels));
                                    foreach (var observer in new[] { PresenceRole.Tragedian, PresenceRole.Audience })
                                        foreach (var watching in new[] { false, true })
                                        {
                                            var watches = observer == PresenceRole.Tragedian && watching;
                                            Assert.AreEqual(PresenceModel.Truly(viewer => PresenceModel.Seen(settings, viewer), observer, watches),
                                                PresenceModel.SeesYou(observer, watches, who), settings + ", the eye of " + observer);
                                            Assert.AreEqual(PresenceModel.Truly(viewer => PresenceModel.Audible(settings, viewer), observer, watches),
                                                PresenceModel.HearsYou(observer, watches, heardLevel), settings + ", the ear of " + observer);
                                        }
                                }
        }

        [Test]
        public void TheLevelsAreFarEnoughApart()
        {
            var values = Enumerable.Range(1, PresenceModel.WhoLevels).Select(PresenceModel.LevelValue).ToList();
            for (var index = 1; index < values.Count; index++)
                Assert.GreaterOrEqual(values[index] - values[index - 1], 2f * PresenceModel.LevelSlack - 1e-4f);
            Assert.Greater(values[0] - PresenceModel.LevelSlack, PresenceModel.NoBeacon);
            Assert.Less(values[values.Count - 1], 1f);
        }
    }
}
