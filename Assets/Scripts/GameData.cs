using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// ---- Data loaded from Resources/customers.json ----

[Serializable] public class SlotDef { public int slot; public string key; public string note; }
[Serializable] public class IngredientDef { public string id; public string name; public string group; }
[Serializable] public class OrderDef { public string name; public string[] ingredients; }
[Serializable] public class RewardDef { public string type; public float durationSeconds; public float multiplier; public string requiresMood; }

[Serializable]
public class CustomerDef
{
    public string id;
    public string name;
    public string trait;
    public float patienceSeconds;
    public float happyBonusPercent;
    public float angryPenaltyPercent;
    public int minStage;
    public float spawnChancePercent;
    public int maxOnScreen;
    public OrderDef[] orders;
    public RewardDef reward;
}

[Serializable]
public class GameDataRoot
{
    public int version;
    public int basePointsPerIngredient;
    public SlotDef[] slots;
    public IngredientDef[] ingredients;
    public CustomerDef[] customers;
    public CustomerDef[] superCustomers;

    public static GameDataRoot Load()
    {
        var ta = Resources.Load<TextAsset>("customers");
        if (ta == null) { Debug.LogError("Resources/customers.json not found"); return null; }
        return JsonUtility.FromJson<GameDataRoot>(ta.text);
    }
}

public enum Mood { Happy, Neutral, Angry }

// ---- Pure rules (no scene access, easy to test) ----

public static class Rules
{
    public const float RoundSeconds = 60f;   // [OPEN in plan] round length per stage
    public const float SlowSeconds = 5f;     // slower than this at the front = 50% points
    public const float BuffSeconds = 10f;
    public const int SlotCount = 8;

    public static Mood GetMood(float frontTime, float patience)
    {
        float r = frontTime / patience;
        if (r < 0.5f) return Mood.Happy;
        if (r < 1f) return Mood.Neutral;
        return Mood.Angry;
    }

    // An ingredient can be added if the order still needs one more of it.
    public static bool CanAdd(string[] order, List<string> selection, string ingredient)
    {
        int need = order.Count(x => x == ingredient);
        int have = selection.Count(x => x == ingredient);
        return have < need;
    }

    public static bool IsInOrder(string[] order, List<string> selection)
    {
        if (selection.Count != order.Length) return false;
        for (int i = 0; i < order.Length; i++) if (selection[i] != order[i]) return false;
        return true;
    }

    // All modifiers are added as percentages of base points and applied once.
    public static int Score(int length, int basePerIngredient, bool inOrder, Mood mood,
                            float happyPct, float angryPct, int wrongKeys, int discards,
                            float frontTime, bool doublePoints)
    {
        float mod = (inOrder ? 10f : 0f)
                  + (mood == Mood.Happy ? happyPct : mood == Mood.Angry ? -angryPct : 0f)
                  - wrongKeys * 25f
                  - discards * 10f;
        float pts = length * basePerIngredient * Mathf.Max(0f, 1f + mod / 100f);
        if (frontTime > SlowSeconds) pts *= 0.5f;
        if (doublePoints) pts *= 2f;
        return Mathf.RoundToInt(pts);
    }

    // Returns 8 ingredient ids, one per fixed slot (index 0 = Q ... 7 = P).
    // Every unique ingredient of the order is present. Decoys come from the same group
    // as an order ingredient first, then from anything else. No duplicates. Shuffled.
    public static string[] BuildLayout(string[] order, IngredientDef[] all)
    {
        var byId = all.ToDictionary(i => i.id);
        var result = order.Distinct().ToList();
        var groups = result.Select(id => byId[id].group).Distinct().ToList();

        var sameGroup = all.Where(i => !result.Contains(i.id) && groups.Contains(i.group)).Select(i => i.id).ToList();
        Shuffle(sameGroup);
        foreach (var id in sameGroup) { if (result.Count >= SlotCount) break; result.Add(id); }

        var others = all.Where(i => !result.Contains(i.id)).Select(i => i.id).ToList();
        Shuffle(others);
        foreach (var id in others) { if (result.Count >= SlotCount) break; result.Add(id); }

        Shuffle(result);
        return result.ToArray();
    }

    public static void Shuffle<T>(IList<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
