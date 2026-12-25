using System;
using System.Collections.Generic;

namespace Riftmaw.Evolution;

internal enum Trait { DorsalTargeting, HardenedCarapace, AcceleratedRegeneration, ThermalDischarge, AtomicInterception, FocusedFission }

internal sealed class Mutation
{
    private readonly Random random;
    private readonly double[] pressure = new double[6];
    private readonly HashSet<Trait> acquired = new();
    private readonly List<Trait> choices = new();
    private int lastTeleporter = -1;
    private int pending;
    internal int Form { get; private set; } = 2;
    internal int Required => Form == 2 ? 100 : Form == 3 ? 150 : 0;
    internal double Points { get; private set; }
    internal int Count => acquired.Count;
    internal bool Ready => pending > 0;
    internal IReadOnlyList<Trait> Choices => choices;
    internal bool Has(Trait trait) => acquired.Contains(trait);
    internal IEnumerable<Trait> Acquired => acquired;
    internal Mutation(int seed) => random = new Random(seed);

    private void Gain(double amount)
    {
        if (Form == 4 || Ready) return;
        Points = Math.Min(Required, Points + amount);
        if (Points >= Required) pending = 1;
    }

    internal void Kill(bool elite, bool boss, bool flying, bool crowded)
    {
        if (flying) pressure[(int)Trait.DorsalTargeting]++;
        if (boss) pressure[(int)Trait.FocusedFission] += 4;
        if (crowded) pressure[(int)Trait.ThermalDischarge]++;
        Gain(boss ? 20 : elite ? 4 : 1);
    }

    internal void Hit(double fraction, bool flying, bool ranged, bool boss, bool frequent, bool crowded)
    {
        if (!(fraction > 0)) return;
        fraction = Math.Min(fraction, 1);
        if (fraction >= 0.12) pressure[(int)Trait.HardenedCarapace] += 3;
        if (frequent) pressure[(int)Trait.AcceleratedRegeneration]++;
        if (ranged) pressure[(int)Trait.AtomicInterception]++;
        if (flying) pressure[(int)Trait.DorsalTargeting] += 2;
        if (boss) pressure[(int)Trait.FocusedFission]++;
        if (crowded) pressure[(int)Trait.ThermalDischarge] += 2;
        Gain(20 * fraction);
    }

    internal void Teleporter(int stage)
    {
        if (stage <= lastTeleporter) return;
        lastTeleporter = stage;
        if (Form < 4) Gain(25);
        else if (Count + pending < 4) pending++;
    }

    internal void Offer()
    {
        if (!Ready || choices.Count != 0) return;
        // Weighted sampling without replacement. Keep the offer stable until accepted.
        var pool = new List<Trait>();
        foreach (Trait trait in Enum.GetValues(typeof(Trait)))
            if (!Has(trait)) pool.Add(trait);
        double Weight(Trait trait) => 1 + Math.Min(pressure[(int)trait], 24);
        while (choices.Count < 3 && pool.Count > 0)
        {
            double total = 0;
            foreach (var trait in pool) total += Weight(trait);
            double roll = random.NextDouble() * total;
            int i = 0;
            while (i < pool.Count - 1 && (roll -= Weight(pool[i])) >= 0) i++;
            choices.Add(pool[i]);
            pool.RemoveAt(i);
        }
        Array.Clear(pressure, 0, pressure.Length);
    }

    internal bool Choose(int index)
    {
        if (index < 0 || index >= choices.Count) return false;
        acquired.Add(choices[index]);
        choices.Clear();
        pending--;
        if (Form < 4) Form++;
        Points = 0;
        return true;
    }
}
