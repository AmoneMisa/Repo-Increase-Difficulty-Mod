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

// ---- New Year event
Check(WinterRules.InSeason(12, 20) && WinterRules.InSeason(12, 31) && WinterRules.InSeason(1, 1) && WinterRules.InSeason(1, 14), "Winter: 20 December to 14 January");
Check(!WinterRules.InSeason(12, 19) && !WinterRules.InSeason(1, 15) && !WinterRules.InSeason(7, 1) && !WinterRules.InSeason(2, 5), "Winter: not outside the season");
Check(WinterRules.Active(WinterMode.Auto, 12, 25) && !WinterRules.Active(WinterMode.Auto, 6, 10), "Winter: Auto follows the calendar");
Check(WinterRules.Active(WinterMode.Always, 6, 10) && !WinterRules.Active(WinterMode.Off, 12, 31), "Winter: Always and Off ignore the calendar");
Check(WinterRules.PileCount(0f) == 3 && WinterRules.PileCount(1f) == 6 && WinterRules.PileCount(.5f) is >= 3 and <= 6, "Winter: three to six snow piles");
Check(WinterRules.IceCount(0f) == 4 && WinterRules.IceCount(1f) == 8 && WinterRules.IceCount(-2f) == 4, "Winter: four to eight ice puddles");
Check(WinterRules.IceRadius(0f) == WinterRules.IceRadiusMin && WinterRules.IceRadius(9f) == WinterRules.IceRadiusMax, "Winter: puddle size stays in range");
Check(WinterRules.Take(0) == 1 && WinterRules.Take(2) == 3 && WinterRules.Take(3) == 3, "Winter: at most three snowballs carried");
Check(!WinterRules.CanTake(3, 5f) && !WinterRules.CanTake(1, .1f) && WinterRules.CanTake(1, 1f), "Winter: no taking with full hands or too fast");
Check(!WinterRules.CanThrow(0, 5f) && !WinterRules.CanThrow(2, .1f) && WinterRules.CanThrow(1, 1f), "Winter: no throwing empty-handed or too fast");
Check(WinterRules.MonsterDamage > 0 && WinterRules.MonsterDamage <= 3, "Winter: snowballs only scratch monsters");
Check(WinterRules.OnIce(1f, 0f, 1f, 1.5f) && !WinterRules.OnIce(1.2f, 0f, 1.2f, 1.5f), "Winter: on the puddle inside its radius only");
Check(!WinterRules.OnIce(0f, 2f, 0f, 1.5f), "Winter: a puddle on another floor does not count");
Check(WinterRules.Slips(0f, true, false, 4f, .02f, 10f), "Winter: running on ice can slip");
Check(!WinterRules.Slips(0f, true, true, 4f, .02f, 10f), "Winter: crouching never slips");
Check(!WinterRules.Slips(0f, true, false, .5f, .02f, 10f), "Winter: standing still never slips");
Check(!WinterRules.Slips(0f, true, false, 4f, .02f, 1f), "Winter: no second slip right after getting up");
Check(!WinterRules.Slips(.5f, false, false, 2f, .02f, 10f), "Winter: walking rarely slips");
int runSlips = 0, walkSlips = 0;
var rng = new Random(5);
for (int i = 0; i < 6000; i++) { if (WinterRules.Slips((float)rng.NextDouble(), true, false, 4f, 1f / 60f, 10f)) runSlips++; if (WinterRules.Slips((float)rng.NextDouble(), false, false, 2f, 1f / 60f, 10f)) walkSlips++; }
Check(runSlips > walkSlips * 3, "Winter: running slips far more often than walking");
Check(runSlips is > 40 and < 140, "Winter: about one slip per second of running on ice");
Check(WinterRules.MonsterSlips(.1f, 2f, 20f) && !WinterRules.MonsterSlips(.9f, 2f, 20f), "Winter: monsters slip by chance");
Check(!WinterRules.MonsterSlips(0f, .2f, 20f) && !WinterRules.MonsterSlips(0f, 2f, 1f), "Winter: a standing monster never slips, nor one that just slipped");

// ---- Ice puddle mesh and texture
int iceSeed = IcePuddleShape.Seed(12.34f, 0f, -7.5f);
Check(iceSeed == IcePuddleShape.Seed(12.34f, 0f, -7.5f) && iceSeed != IcePuddleShape.Seed(-7.5f, 0f, 12.34f), "Ice: the same spot gives the same puddle on every client");
IcePuddleShape.Mesh(iceSeed, 1.5f, out var icePos, out var iceUv, out var iceTris);
int iceVerts = icePos.Length / 3;
Check(iceUv.Length == iceVerts * 2 && iceTris.Length % 3 == 0 && iceTris.All(t => t >= 0 && t < iceVerts), "Ice: one valid mesh");
IcePuddleShape.Mesh(iceSeed, 1.5f, out var icePos2, out _, out _);
Check(icePos.SequenceEqual(icePos2), "Ice: the mesh is the same every time");
bool edgeOnFloor = true, insideTexture = true; float minEdge = 9f, maxEdge = 0f;
for (int i = iceVerts - IcePuddleShape.Segments; i < iceVerts; i++)
{
    edgeOnFloor &= Math.Abs(icePos[i * 3 + 1]) < 1e-6f;
    float r = MathF.Sqrt(icePos[i * 3] * icePos[i * 3] + icePos[i * 3 + 2] * icePos[i * 3 + 2]) / 1.5f;
    minEdge = Math.Min(minEdge, r); maxEdge = Math.Max(maxEdge, r);
}
for (int i = 0; i < iceUv.Length; i++) insideTexture &= iceUv[i] > 0f && iceUv[i] < 1f;
Check(edgeOnFloor && Math.Abs(icePos[1] - IcePuddleShape.Dome) < 1e-6f, "Ice: a low dome whose edge meets the floor");
Check(minEdge >= .7f && maxEdge <= IcePuddleShape.Edge.MaxShare && maxEdge - minEdge > .1f, "Ice: a ragged edge, never far off the puddle size");
Check(insideTexture, "Ice: the whole puddle maps inside its texture");
var iceTex = IcePuddleShape.Texture(iceSeed);
Check(iceTex.Length == IcePuddleShape.TextureSize * IcePuddleShape.TextureSize * 4 && iceTex.SequenceEqual(IcePuddleShape.Texture(iceSeed)), "Ice: the texture is the same every time");
float Bright(int x, int y) { int at = (y * IcePuddleShape.TextureSize + x) * 4; return iceTex[at] + iceTex[at + 1] + iceTex[at + 2]; }
int hn = IcePuddleShape.TextureSize / 2;
float rimEdge = 0f; int rimCount = 0;
for (int s2 = 0; s2 < 72; s2++)
{
    float a = s2 * MathF.PI * 2f / 72f, r = new IcePuddleShape.Edge(iceSeed).At(a) * .97f / (2f * IcePuddleShape.Edge.Reach);
    rimEdge += Bright(hn + (int)(MathF.Cos(a) * r * IcePuddleShape.TextureSize), hn + (int)(MathF.Sin(a) * r * IcePuddleShape.TextureSize)); rimCount++;
}
// The clear inside: the median of a ring halfway out (cracks and glints cross it, but most of it is bare ice).
var inside = new List<float>();
for (int s2 = 0; s2 < 72; s2++)
{
    float a = s2 * MathF.PI * 2f / 72f, r = new IcePuddleShape.Edge(iceSeed).At(a) * .5f / (2f * IcePuddleShape.Edge.Reach);
    inside.Add(Bright(hn + (int)(MathF.Cos(a) * r * IcePuddleShape.TextureSize), hn + (int)(MathF.Sin(a) * r * IcePuddleShape.TextureSize)));
}
inside.Sort();
Check(rimEdge / rimCount > inside[inside.Count / 2] + 60f, "Ice: the frosted rim is lighter than the clear inside");

// ---- Snow pile mesh and texture
int pileSeed = SnowPileShape.Seed(-3.2f, 0f, 8.9f);
Check(pileSeed == SnowPileShape.Seed(-3.2f, 0f, 8.9f) && pileSeed != SnowPileShape.Seed(8.9f, 0f, -3.2f), "Pile: the same spot gives the same pile on every client");
SnowPileShape.Mesh(pileSeed, out var pilePos, out var pileUv, out var pileTris);
int pileVerts = pilePos.Length / 3;
Check(pileUv.Length == pileVerts * 2 && pileTris.Length % 3 == 0 && pileTris.All(t => t >= 0 && t < pileVerts), "Pile: one valid mesh, snowballs included");
SnowPileShape.Mesh(pileSeed, out var pilePos2, out _, out _);
Check(pilePos.SequenceEqual(pilePos2), "Pile: the mesh is the same every time");
float pileTop = 0f; for (int i = 1; i < pilePos.Length; i += 3) pileTop = Math.Max(pileTop, pilePos[i]);
Check(pileTop > .3f && pileTop <= SnowPileShape.MaxHeight + .1f, "Pile: knee-high, snowballs on top");
int rimStart = 1 + (SnowPileShape.Rings - 1) * SnowPileShape.Segments;
bool rimSunk = true; for (int i = rimStart; i < rimStart + SnowPileShape.Segments; i++) rimSunk &= Math.Abs(pilePos[i * 3 + 1] + SnowPileShape.Sink) < 1e-6f;
Check(rimSunk, "Pile: the edge sinks into the floor, no gap underneath");
var pileShape = new SnowPileShape.Shape(pileSeed);
Check(pileShape.Balls.All(b => b.Y - b.R < pileShape.HeightAt(b.X, b.Z) && b.Y > pileShape.HeightAt(b.X, b.Z)), "Pile: snowballs are bedded into the snow, not floating or buried");
float bumpy = 0f; for (int i = 0; i < 40; i++) { float x = -.3f + i * .015f; bumpy += Math.Abs(pileShape.HeightAt(x + .015f, .05f) - 2f * pileShape.HeightAt(x, .05f) + pileShape.HeightAt(x - .015f, .05f)); }
Check(bumpy > .002f, "Pile: the surface is lumpy, not a smooth dome");
var pileTex = SnowPileShape.Texture(pileSeed);
Check(pileTex.Length == SnowPileShape.TextureSize * SnowPileShape.TextureSize * 4 && pileTex.SequenceEqual(SnowPileShape.Texture(pileSeed)), "Pile: the texture is the same every time");
float pileMean = 0f; for (int i = 0; i < pileTex.Length; i += 4) pileMean += pileTex[i + 2]; pileMean /= pileTex.Length / 4;
Check(pileMean > 200f, "Pile: the texture reads as white snow");

Console.WriteLine("EVENT_TESTS_PASS: " + checks);
