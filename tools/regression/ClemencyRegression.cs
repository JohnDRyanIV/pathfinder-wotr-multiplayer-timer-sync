using System;
using System.Linq;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using WotR.Testing.Offline;
using Xunit;

namespace WotR.Testing.BattleTests
{
    // Exercises the recipient's actual blueprint callbacks in the offline game.
    // Equipment, aura membership, turn expiry and spider creation are outside this probe.
    [Collection("battles")]
    public sealed class ClemencyRegression
    {
        private const string Diehard = "86669ce8759f9d7478565db69b8c19ad";
        private const string Effect = "44469ce24e3102048bf64e14dd408cfc";
        private const string LastStand = "13e02bd5d2514687bf9a27eeb11b9914";
        private const string OnSpawn = "56f52d137c164c65a40afd0c02e0b782";

        private readonly BattleGame game;
        public ClemencyRegression(BattleGame fixture) => game = fixture;

        // Both branches end the first hit with the same HP and parent effect.
        // Check whether attaching that effect late can recover the missed trigger.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ParentActivationRelativeToCrossingHit(bool late)
        {
            game.RequireGame();
            var scenario = new BattleScenario("clemency-order") { MainCharacter = "target", Area = Guids.KenabresBurning };
            scenario.Unit("target", "party", Guids.Fighter).WithFact(Diehard).At(47.2f, 40, -65.2f);
            scenario.Unit("attacker", "enemies", Guids.Cultist).At(52, 40, -68);
            using var battle = OfflineBattle.Start(scenario, seed: 11);
            var target = battle.Unit("target");
            var attacker = battle.Unit("attacker");
            Buff Find(string guid) => target.Buffs.Enumerable.SingleOrDefault(b => b.Blueprint.AssetGuid.ToString() == guid);
            var blueprint = OfflineGame.Blueprint<BlueprintBuff>(Effect);
            void Attach() => RuleScope.Run("clemency parent", () => target.AddBuff(blueprint, target, TimeSpan.FromMinutes(1)));
            void Hit(int amount)
            {
                Assert.Equal(amount, target.HPLeft);
                Assert.Equal(0, target.TemporaryHP);
                RuleDealDamage hit = null;
                RuleScope.Run("clemency crossing", () => hit = Rulebook.Trigger(new RuleDealDamage(attacker, target,
                    new DirectDamage(new DiceFormula(1, DiceType.One), amount - 1))));
                Assert.Equal(amount, hit.Result);
                Assert.Equal(0, target.HPLeft);
            }
            void Heal() => RuleScope.Run("clemency recovery", () => Rulebook.Trigger(new RuleHealDamage(target, target, 2)));

            var initial = target.HPLeft;
            Assert.True(initial > 2);
            Assert.Null(Find(Effect));
            if (!late) Attach();
            Assert.Equal(!late, Find(Effect) != null);
            Assert.Null(Find(LastStand));
            Assert.Null(Find(OnSpawn));
            Hit(initial);
            if (late) Attach();
            var parent = Find(Effect);
            Assert.NotNull(parent);
            Assert.Equal(0, target.HPLeft);
            if (late)
            {
                Assert.Null(Find(LastStand));
                Assert.Null(Find(OnSpawn));
                // Confirm this same parent is functional on a fresh crossing.
                Heal();
                Hit(2);
            }
            Assert.Same(parent, Find(Effect));
            var stand = Find(LastStand);
            var marker = Find(OnSpawn);
            Assert.NotNull(stand);
            Assert.NotNull(marker);
            Assert.Equal(TimeSpan.FromSeconds(6), stand.TimeLeft);
            Assert.True(marker.IsPermanent);

            // Unity is required for the zero-HP deactivation branch.
            Heal();
            Assert.True(target.HPLeft > 0);
            RuleScope.Run("clemency deactivate", () => stand.Remove());
            Assert.Null(Find(LastStand));
            Assert.Null(Find(OnSpawn));
        }

        [Theory]
        [InlineData(false, 0)]
        [InlineData(true, 1)]
        [InlineData(true, 0)]
        public void DiehardDamageThreshold(bool hasEffect, int expectedHP)
        {
            game.RequireGame();
            var scenario = new BattleScenario("clemency") { MainCharacter = "target", Area = Guids.KenabresBurning };
            var recipient = scenario.Unit("target", "party", Guids.Fighter).WithFact(Diehard);
            if (hasEffect) recipient.WithBuff(Effect);
            recipient.At(47.2f, 40, -65.2f);
            scenario.Unit("attacker", "enemies", Guids.Cultist).At(52, 40, -68);
            using var battle = OfflineBattle.Start(scenario, seed: 11);
            var target = battle.Unit("target");
            var attacker = battle.Unit("attacker");
            Buff Find(string guid)
            {
                var blueprint = OfflineGame.Blueprint<BlueprintBuff>(guid);
                return target.Buffs.Enumerable.SingleOrDefault(b => b.Blueprint == blueprint);
            }

            Assert.Equal(hasEffect, Find(Effect) != null);
            Assert.Null(Find(LastStand));
            Assert.Null(Find(OnSpawn));
            var before = target.HPLeft;
            Assert.True(before > 1);
            RuleDealDamage hit = null;
            RuleScope.Run("clemency damage", () =>
            {
                var damage = new DirectDamage(new DiceFormula(1, DiceType.One), before - expectedHP - 1);
                hit = Rulebook.Trigger(new RuleDealDamage(attacker, target, damage));
            });
            Assert.Equal(before - expectedHP, hit.Result);
            Assert.Equal(expectedHP, target.HPLeft);
            if (!hasEffect || expectedHP > 0)
            {
                Assert.Null(Find(LastStand));
                Assert.Null(Find(OnSpawn));
                return;
            }

            var stand = Find(LastStand);
            var marker = Find(OnSpawn);
            Assert.NotNull(stand);
            Assert.NotNull(marker);
            Assert.Equal(TimeSpan.FromSeconds(6), stand.TimeLeft);
            Assert.True(marker.IsPermanent);

            // Deactivation at zero loads a Unity asset. Exercise that path in NativeClemencyProbe.
            // Deactivate explicitly after healing to exercise the non-summoning branch.
            RuleScope.Run("clemency heal", () => Rulebook.Trigger(new RuleHealDamage(target, target, 2)));
            Assert.True(target.HPLeft > 0);
            Assert.Same(stand, Find(LastStand));
            Assert.Same(marker, Find(OnSpawn));
            RuleScope.Run("clemency deactivate", () => stand.Remove());
            Assert.Null(Find(LastStand));
            Assert.Null(Find(OnSpawn));
            Assert.NotNull(Find(Effect));
        }
    }
}
