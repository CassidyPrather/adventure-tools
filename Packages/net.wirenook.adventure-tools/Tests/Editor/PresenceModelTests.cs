using NUnit.Framework;
using Wirenook.AdventureTools.Core;

namespace Wirenook.AdventureTools.Tests
{
    public class PresenceModelTests
    {
        private static readonly Viewer[] Viewers =
        {
            Viewer.Self, Viewer.Member, Viewer.Marked, Viewer.Stranger, new Viewer(false, true, true),
        };

        private static PresencePreset Named(string label)
        {
            foreach (var preset in PresenceModel.Presets)
                if (preset.Label == label)
                    return preset;
            Assert.Fail("No preset is called " + label + ".");
            return default;
        }

        [Test]
        public void TheWearerAndTheBackstageAlwaysSeeAndHear()
        {
            foreach (var preset in PresenceModel.Presets)
            {
                foreach (var viewer in new[] { Viewer.Self, Viewer.Member, new Viewer(false, true, true) })
                {
                    Assert.IsTrue(PresenceModel.Drawn(preset.Shown, viewer), preset.Label + ": " + viewer + " sees");
                    Assert.IsTrue(PresenceModel.Audible(preset.Heard, viewer), preset.Label + ": " + viewer + " hears");
                }
            }
        }

        [Test]
        public void EveryoneIsThePlainAvatar()
        {
            var preset = Named("Everyone");
            foreach (var viewer in Viewers)
            {
                Assert.IsTrue(PresenceModel.Drawn(preset.Shown, viewer), viewer + " sees");
                Assert.IsFalse(PresenceModel.Spectral(preset.Shown, viewer), viewer + " sees no spectre");
                Assert.IsTrue(PresenceModel.Audible(preset.Heard, viewer), viewer + " hears");
            }
        }

        [Test]
        public void AGhostIsForTheBackstageAlone()
        {
            var preset = Named("Ghost");
            foreach (var outsider in new[] { Viewer.Stranger, Viewer.Marked })
            {
                Assert.IsFalse(PresenceModel.Drawn(preset.Shown, outsider), outsider + " sees nothing");
                Assert.IsFalse(PresenceModel.Audible(preset.Heard, outsider), outsider + " hears nothing");
            }

            Assert.IsTrue(PresenceModel.Spectral(preset.Shown, Viewer.Member));
            Assert.IsTrue(PresenceModel.Spectral(preset.Shown, Viewer.Self));
        }

        [Test]
        public void NarratingIsHeardByAllAndSeenByNone()
        {
            var preset = Named("Narrate");
            Assert.IsFalse(PresenceModel.Drawn(preset.Shown, Viewer.Stranger));
            Assert.IsTrue(PresenceModel.Audible(preset.Heard, Viewer.Stranger));
            Assert.IsFalse(PresenceModel.Drawn(preset.Shown, Viewer.Marked));
            Assert.IsTrue(PresenceModel.Audible(preset.Heard, Viewer.Marked));
        }

        [Test]
        public void AWhisperIsHeardByTheChosenAndSeenByNone()
        {
            var preset = Named("Whisper");
            Assert.IsFalse(PresenceModel.Drawn(preset.Shown, Viewer.Marked));
            Assert.IsTrue(PresenceModel.Audible(preset.Heard, Viewer.Marked));
            Assert.IsFalse(PresenceModel.Drawn(preset.Shown, Viewer.Stranger));
            Assert.IsFalse(PresenceModel.Audible(preset.Heard, Viewer.Stranger));
        }

        [Test]
        public void AppearingIsSeenAndHeardByTheChosenAsTheAvatarIs()
        {
            var preset = Named("Appear");
            Assert.IsTrue(PresenceModel.Drawn(preset.Shown, Viewer.Marked));
            Assert.IsFalse(PresenceModel.Spectral(preset.Shown, Viewer.Marked), "the chosen see the avatar, not a spectre");
            Assert.IsTrue(PresenceModel.Audible(preset.Heard, Viewer.Marked));
            Assert.IsFalse(PresenceModel.Drawn(preset.Shown, Viewer.Stranger));
            Assert.IsFalse(PresenceModel.Audible(preset.Heard, Viewer.Stranger));
            Assert.IsTrue(PresenceModel.Spectral(preset.Shown, Viewer.Member), "the backstage still see who is not there for everyone");
        }

        [Test]
        public void ASpectreIsOnlyEverSeenByThoseWhoSeeTheWearer()
        {
            foreach (Reach shown in System.Enum.GetValues(typeof(Reach)))
                foreach (var viewer in Viewers)
                    if (PresenceModel.Spectral(shown, viewer))
                        Assert.IsTrue(PresenceModel.Drawn(shown, viewer), shown + ", " + viewer);
        }

        [Test]
        public void ASettingSurvivesItsTwoBits()
        {
            foreach (Reach reach in System.Enum.GetValues(typeof(Reach)))
                Assert.AreEqual(reach, PresenceModel.FromBits(PresenceModel.Few(reach), PresenceModel.WithChosen(reach)));
            Assert.AreEqual(Reach.Everyone, PresenceModel.FromBits(false, true), "the second bit means nothing without the first");
        }

        [Test]
        public void TheFiveCasesAreAllThere()
        {
            Assert.AreEqual(5, PresenceModel.Presets.Count);
            Assert.AreEqual(Reach.Backstage, Named("Ghost").Heard);
            Assert.AreEqual(Reach.Everyone, Named("Narrate").Heard);
            Assert.AreEqual(Reach.Chosen, Named("Whisper").Heard);
            Assert.AreEqual(Reach.Chosen, Named("Appear").Shown);
        }

        [Test]
        public void TheInvisibleSwitchHidesFromTheRoomAndNeverFromBackstage()
        {
            foreach (Reach shown in System.Enum.GetValues(typeof(Reach)))
            {
                Assert.IsFalse(PresenceModel.Drawn(shown, true, Viewer.Stranger), shown + ": a stranger");
                Assert.IsFalse(PresenceModel.Drawn(shown, true, Viewer.Marked), shown + ": someone chosen");
                Assert.IsTrue(PresenceModel.Drawn(shown, true, Viewer.Member), shown + ": someone backstage");
                Assert.IsTrue(PresenceModel.Drawn(shown, true, Viewer.Self), shown + ": the wearer");
                Assert.IsTrue(PresenceModel.Spectral(shown, true, Viewer.Self), shown + ": the wearer sees a spectre, and so knows");
                Assert.IsTrue(PresenceModel.Spectral(shown, true, Viewer.Member), shown + ": backstage sees a spectre");
            }
        }

        [Test]
        public void BackstageIsNeverLeftOut()
        {
            foreach (Reach shown in System.Enum.GetValues(typeof(Reach)))
            {
                foreach (Reach heard in System.Enum.GetValues(typeof(Reach)))
                {
                    foreach (var unseen in new[] { false, true })
                    {
                        Assert.IsTrue(PresenceModel.Drawn(shown, unseen, Viewer.Member));
                        Assert.IsTrue(PresenceModel.Audible(heard, Viewer.Member));
                    }
                }
            }
        }

        [Test]
        public void AnApparitionIsForTheChosenAlone()
        {
            Assert.IsTrue(PresenceModel.Apparent(Reach.Chosen, Reach.Chosen, false, Viewer.Marked));
            Assert.IsTrue(PresenceModel.Apparent(Reach.Everyone, Reach.Chosen, false, Viewer.Marked), "heard by the chosen alone, while everyone sees");
            Assert.IsTrue(PresenceModel.Apparent(Reach.Chosen, Reach.Everyone, false, Viewer.Marked));
            Assert.IsFalse(PresenceModel.Apparent(Reach.Everyone, Reach.Everyone, false, Viewer.Marked), "nothing is for them alone");
            Assert.IsFalse(PresenceModel.Apparent(Reach.Backstage, Reach.Chosen, false, Viewer.Marked), "they do not see the wearer at all");
            Assert.IsFalse(PresenceModel.Apparent(Reach.Chosen, Reach.Chosen, true, Viewer.Marked), "invisible is invisible");
            Assert.IsFalse(PresenceModel.Apparent(Reach.Chosen, Reach.Chosen, false, Viewer.Stranger));
            Assert.IsFalse(PresenceModel.Apparent(Reach.Chosen, Reach.Chosen, false, Viewer.Member), "backstage sees a spectre");
            Assert.IsFalse(PresenceModel.Apparent(Reach.Chosen, Reach.Chosen, false, new Viewer(false, true, true)));
            Assert.IsFalse(PresenceModel.Apparent(Reach.Chosen, Reach.Chosen, false, Viewer.Self));
            Assert.LessOrEqual(PresenceModel.ApparitionLight, 0.5f, "over a half the shader leaves pixels out");
        }

        [Test]
        public void EveryPresetIsFoundByItsSettings()
        {
            for (var index = 0; index < PresenceModel.Presets.Count; index++)
                Assert.AreEqual(index + 1, PresenceModel.PresetFor(PresenceModel.Presets[index].Shown, PresenceModel.Presets[index].Heard));
            Assert.AreEqual(0, PresenceModel.PresetFor(Reach.Everyone, Reach.Backstage), "seen and not heard is no preset");
        }

        [Test]
        public void ThreeCuesTravelAsTwoBits()
        {
            Assert.AreEqual(3, PresenceModel.Cues.Count);
            var seen = new System.Collections.Generic.HashSet<int>();
            for (var cue = 1; cue <= PresenceModel.Cues.Count; cue++)
            {
                var bits = (PresenceModel.CueBitLow(cue) ? 1 : 0) + (PresenceModel.CueBitHigh(cue) ? 2 : 0);
                Assert.AreEqual(cue, bits);
                Assert.IsTrue(seen.Add(bits));
            }
        }
    }
}
