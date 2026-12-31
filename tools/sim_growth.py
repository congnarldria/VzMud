#!/usr/bin/env python3
"""Simulate Lv 1 -> 99 stat growth and death reverse-roll neutrality from content/classes.json."""
import json
import os
import random

ATTRS = ["str", "dex", "con", "intel", "wis", "luk"]

def roll_level(rng, cls, sign=1):
    gains = {}
    rolls = cls["maxGainPerLevel"]
    for a in ATTRS:
        p = cls["growth"][a]
        c = 0
        for _ in range(rolls):
            if rng.random() < p:
                c += 1
        gains[a] = c * sign
    return gains

def sim_route(rng, by_id, route_ids, trials=2000):
    totals = []
    max_single = []
    for _ in range(trials):
        stats = dict(by_id[route_ids[0]]["start"])
        for lv in range(2, 100):
            if lv >= 90 and len(route_ids) > 3:
                cid = route_ids[3]
            elif lv >= 60 and len(route_ids) > 2:
                cid = route_ids[2]
            elif lv >= 30 and len(route_ids) > 1:
                cid = route_ids[1]
            else:
                cid = route_ids[0]
            g = roll_level(rng, by_id[cid], +1)
            for a in ATTRS:
                stats[a] += g[a]
        totals.append(sum(stats.values()))
        max_single.append(max(stats.values()))
    totals.sort()
    p01 = totals[int(trials * 0.01)]
    p99 = totals[int(trials * 0.99)]
    avg_tot = sum(totals) / trials
    avg_top = sum(max_single) / trials
    return avg_tot, p01, p99, avg_top

def sim_death_neutrality(rng, cls, cycles=2000):
    stats = {a: 200 for a in ATTRS}  # well above floor to measure pure drift
    start_total = sum(stats.values())
    for _ in range(cycles):
        up = roll_level(rng, cls, +1)
        down = roll_level(rng, cls, -1)
        for a in ATTRS:
            stats[a] = max(cls["start"][a], stats[a] + up[a] + down[a])
    drift = (sum(stats.values()) - start_total) / cycles
    return drift

def main():
    path = os.path.join(os.path.dirname(__file__), "..", "content", "classes.json")
    with open(path, encoding="utf-8") as f:
        data = json.load(f)
    by_id = {c["id"]: c for c in data["classes"]}
    for c in by_id.values():
        for field in ("start", "growth"):
            values = c[field]
            if "int" in values:
                legacy = values.pop("int")
                values.setdefault("intel", legacy)
    rng = random.Random(20261231)

    routes = [
        ("Passerby (1-99)", ["passerby"]),
        ("Warrior -> Berserker -> Warlord -> Titan Breaker (All-Spec)", ["warrior", "berserker", "warlord", "titan-breaker"]),
        ("Warrior -> Knight -> Paladin -> Sovereign Guard (All-Bal)", ["warrior", "knight", "paladin", "sovereign-guard"]),
        ("Mage -> Archmage -> Elementalist -> Star Weaver (All-Spec)", ["mage", "archmage", "elementalist", "star-weaver"]),
        ("Mage -> Battlemage -> Alchemist -> Grand Artificer (All-Bal)", ["mage", "battlemage", "alchemist", "grand-artificer"]),
        ("Rogue -> Assassin -> Nightblade -> Phantom Reaper (All-Spec)", ["rogue", "assassin", "nightblade", "phantom-reaper"]),
        ("Rogue -> Trickster -> Scout -> Pathfinder (All-Bal)", ["rogue", "trickster", "scout", "pathfinder"]),
        ("Cleric -> Priest -> Oracle -> Seraphic Voice (All-Spec)", ["cleric", "priest", "oracle", "seraphic-voice"]),
        ("Cleric -> Monk -> Warden -> Harmony Keeper (All-Bal)", ["cleric", "monk", "warden", "harmony-keeper"]),
    ]

    print(f"{'Route':<62} | {'AvgSum':>6} | {'P01..P99':>11} | {'TopStat':>7}")
    print("-" * 96)
    for label, r in routes:
        avg_tot, p01, p99, avg_top = sim_route(rng, by_id, r, trials=2000)
        print(f"{label:<62} | {avg_tot:6.1f} | {p01:4d} .. {p99:4d} | {avg_top:7.1f}")

    print("\nDeath reverse-roll drift per cycle (2000 cycles):")
    for cid in ["passerby", "warrior", "mage", "rogue", "cleric"]:
        drift = sim_death_neutrality(rng, by_id[cid], cycles=2000)
        print(f"  {cid:<10}: {drift:+.4f} pts/cycle")

if __name__ == "__main__":
    main()
