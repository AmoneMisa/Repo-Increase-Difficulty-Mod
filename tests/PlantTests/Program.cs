using IncreaseHardMod.Plants;

int checks = 0;
void Check(bool ok, string what)
{
    checks++;
    if (!ok) { Console.WriteLine("FAIL: " + what); Environment.Exit(1); }
}

// Flytrap: snaps only after 1.2 s in reach; stepping away resets it.
float dwell = 0f;
for (int i = 0; i < 11; i++) dwell = PlantRules.Dwell(dwell, true, .1f);
Check(!PlantRules.Snaps(dwell), "1.1 s in reach: no snap yet");
dwell = PlantRules.Dwell(dwell, true, .1f);
Check(PlantRules.Snaps(dwell), "1.2 s in reach: snaps");
Check(PlantRules.Dwell(dwell, false, .1f) == 0f, "Stepping away resets the timer");
Check(PlantRules.SwallowSeconds == 8f, "Dead after 8 s");

// Mashing: 16 quick presses get out; slow presses don't.
float mash = 0f;
for (int i = 0; i < 16; i++) mash = PlantRules.Mash(mash, true, .12f);
Check(!PlantRules.Escaped(mash), "Decay eats into the meter");
for (int i = 0; i < 6; i++) mash = PlantRules.Mash(mash, true, .12f);
Check(PlantRules.Escaped(mash), "About 22 presses at 8 a second get out (under 3 s)");
mash = 0f;
for (int i = 0; i < 80; i++) mash = PlantRules.Mash(mash, i % 6 == 0, .1f);
Check(!PlantRules.Escaped(mash), "One press every 0.6 s never gets out");
Check(PlantRules.Mash(0f, false, 1f) == 0f, "The meter never goes below zero");

// A teammate prying it open.
float pry = 0f;
for (int i = 0; i < 15; i++) pry = PlantRules.Rescue(pry, true, .1f);
Check(PlantRules.Rescued(pry), "1.5 s of holding frees the victim");
Check(PlantRules.Rescue(1f, false, .25f) == .5f, "Letting go loses progress twice as fast");

// Spores.
Check(PlantRules.SporeSeconds == 10f, "Spores last 10 s");
Check(PlantRules.Haze(10f) == 1f && PlantRules.Haze(1f) == .5f && PlantRules.Haze(0f) == 0f, "The haze fades over the last 2 s");
bool dark = false, dim = false;
for (float t = 0f; t < 10f; t += .01f)
{
    float f = PlantRules.FlashFlicker(t);
    Check(f >= 0f && f <= PlantRules.SporeFlashBright, "The beam is never brighter than the spore dim");
    if (f <= .05f) dark = true; else dim = true;
}
Check(dark && dim, "The flashlight stutters: dim with short dropouts");

// Counts.
Check(PlantRules.FlytrapCount(0, .1) == 0 && PlantRules.SporeCount(0, .1) == 0, "No level points, no plants");
Check(PlantRules.FlytrapCount(10, .9) == 1 && PlantRules.FlytrapCount(200, .1) == 3, "1 to 3 flytraps");
Check(PlantRules.SporeCount(10, .9) == 2 && PlantRules.SporeCount(200, .1) == 4, "2 to 4 spore patches");

Console.WriteLine($"All {checks} plant checks passed.");
