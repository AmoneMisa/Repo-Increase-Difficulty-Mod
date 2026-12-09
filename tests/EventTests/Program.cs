using IncreaseHardMod.Events;

int checks = 0;
void Check(bool ok, string name) { if (!ok) throw new Exception(name); checks++; Console.WriteLine("PASS: " + name); }
Func<float> Seq(params float[] v) { int i = 0; return () => v[i++ % v.Length]; }

// ---- Cursed Loot
Check(CursedLootRules.Count(3, 30) == 3, "Cursed Loot: the configured count on a full level");
Check(CursedLootRules.Count(5, 6) == 2, "Cursed Loot: never more than a third of the eligible valuables");
Check(CursedLootRules.Count(3, 2) == 1 && CursedLootRules.Count(3, 0) == 0, "Cursed Loot: one on a sparse level, none on an empty one");
Check(CursedLootRules.Value(4200f, 3f) == 12600f && CursedLootRules.Value(1250f, 3f) == 3800f, "Cursed Loot: value times the multiplier, whole $100");
Check(CursedLootRules.Value(4000f, 1f) == 4000f, "Cursed Loot: a multiplier of 1 changes nothing");
Check(!CursedLootRules.Eligible(3000f, soul: true, tiny: false) && !CursedLootRules.Eligible(3000f, false, tiny: true), "Cursed Loot: souls and tiny valuables are never cursed");
Check(!CursedLootRules.Eligible(250000f, false, false) && CursedLootRules.Eligible(9000f, false, false), "Cursed Loot: jackpot rewards are left alone");
Check(CursedLootRules.Kind(.2f) == CurseKind.Lure && CursedLootRules.Kind(.7f) == CurseKind.Drain, "Cursed Loot: half lure, half drain");
Check(CursedLootRules.DrainDamage(100, 1) == 1 && CursedLootRules.DrainDamage(15, 10) == 5, "Cursed Loot: drain stops at the floor");
Check(CursedLootRules.DrainDamage(10, 1) == 0 && CursedLootRules.DrainDamage(5, 3) == 0, "Cursed Loot: drain never kills or hurts below the floor");
Check(CursedLootRules.DrainDamage(80, 0) == 0, "Cursed Loot: drain 0 turns the health drain off");

// ---- Level events
Check(!LevelEventRules.RollSafe(0f, 100f, 1), "Safe: never with a single living player");
Check(LevelEventRules.RollSafe(.2f, 25f, 2) && !LevelEventRules.RollSafe(.3f, 25f, 4), "Safe: rolled against its chance");
Check(!LevelEventRules.RollSafe(0f, 0f, 4) && !LevelEventRules.RollMerchant(0f, 0f), "Events: 0% chance never rolls");
Check(LevelEventRules.RollMerchant(.19f, 20f) && !LevelEventRules.RollMerchant(.2f, 20f), "Merchant: rolled against its chance");

// ---- Safe
Check(SafeRules.Money(0f, 8000, 20000, 0) == 8000 && SafeRules.Money(1f, 8000, 20000, 0) == 20000, "Safe: money spans the configured range");
Check(SafeRules.Money(1f, 8000, 20000, 10) == 30000, "Safe: deeper levels pay 5% more per step");
Check(SafeRules.Money(.5f, 500, 300, 0) % 1000 == 0 && SafeRules.Money(.5f, 500, 300, 0) >= 1000, "Safe: money is whole $1K, at least $1K, even with a bad range");
Check(SafeRules.Bonus(.1f, true) == SafeBonus.Upgrade && SafeRules.Bonus(.5f, true) == SafeBonus.SkillPoint, "Safe: upgrade and skill point bonuses");
Check(SafeRules.Bonus(.7f, true) == SafeBonus.Costume && SafeRules.Bonus(.7f, false) == SafeBonus.Cosmetic, "Safe: no costume pieces when costume rewards are off");
Check(SafeRules.Bonus(.95f, true) == SafeBonus.Cosmetic, "Safe: cosmetic box bonus");
Check(SafeRules.BothHeld(3, 5) && !SafeRules.BothHeld(3, 3) && !SafeRules.BothHeld(3, 0), "Safe: both levers need two different players");
float progress = 0f;
for (int i = 0; i < 10; i++) progress = SafeRules.Progress(progress, true, .1f);
Check(Math.Abs(progress - 1f) < 1e-4f && progress < SafeRules.HoldSeconds, "Safe: a second of holding is not yet enough");
progress = SafeRules.Progress(progress, false, .1f);
Check(progress == 0f, "Safe: letting go of either lever resets the lock");
for (int i = 0; i < 16; i++) progress = SafeRules.Progress(progress, true, .1f);
Check(progress >= SafeRules.HoldSeconds, "Safe: holding both together opens it");

// ---- Merchant
Check(MerchantRules.StaySeconds(6f) == 360f && MerchantRules.StaySeconds(.2f) == 60f, "Merchant: stays the configured minutes, at least one");
Check(MerchantRules.WishCount(0, 40) == 2 && MerchantRules.WishCount(6, 40) == 3 && MerchantRules.WishCount(8, 1) == 1, "Merchant: two wishes, three deep, never more than the level has");
var values = new List<float>();
for (int i = 1; i <= 20; i++) values.Add(i * 1000f); // $1K..$20K
var wishes = MerchantRules.PickWishes(values, 3, Seq(0f, .5f, .99f));
Check(wishes.Count == 3 && wishes.Distinct().Count() == 3, "Merchant: three different wishes");
Check(wishes.All(i => values[i] >= 9000f && values[i] <= 18000f), "Merchant: wishes come from the middle and upper loot, not trinkets or the jackpot");
Check(MerchantRules.PickWishes(new List<float> { 500f, 800f }, 2, Seq(0f)).Count == 2, "Merchant: a sparse level still gets its wishes");
Check(MerchantRules.PickWishes(new List<float>(), 2, Seq(0f)).Count == 0, "Merchant: no valuables, no wishes");
var rewards = MerchantRules.PickRewards(3, true, Seq(0f, 0f, 0f));
Check(rewards.Distinct().Count() == 3, "Merchant: rewards differ while kinds are left");
Check(!MerchantRules.PickRewards(4, false, Seq(.99f, .5f, 0f, 0f)).Contains(MerchantReward.Costume), "Merchant: no costume pieces when costume rewards are off");
Check(MerchantRules.PickRewards(6, true, Seq(.5f)).Count == 6, "Merchant: rewards never run out");
Check(MerchantRules.Clock(359.2f) == "6:00" && MerchantRules.Clock(61f) == "1:01" && MerchantRules.Clock(-3f) == "0:00", "Merchant: countdown reads m:ss");

Console.WriteLine("EVENT_TESTS_PASS: " + checks);
