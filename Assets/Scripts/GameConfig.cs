using System;
using UnityEngine;

// Tunable numbers, loaded from Resources/game-params.json.
// Every field has a default, so a missing or misspelled entry in the JSON falls back to a sane value.
[Serializable] public class RoundParams
{
    public float roundSeconds = 60f, tickSecondsLeft = 15f, warnSecondsLeft = 10f, slowSeconds = 5f;
    public float spawnGapSeconds = 0.9f, angryLeaveMultiplier = 1.5f;
    public int maxCustomersInLine = 5;
    public float autoServeDelaySeconds = 0.25f;   // pause between the last ingredient and the order being served
}
[Serializable] public class MovementParams
{
    public float walkSpeed = 5f, leaveSpeed = 5.5f, lineStartX = -2.8f, lineSpacing = 1.65f, spawnX = 9.5f, doorX = -4.2f, doorZ = 6.4f;
}
[Serializable] public class ScoringParams
{
    public float inOrderBonusPercent = 10f, wrongKeyPenaltyPercent = 25f, discardPenaltyPercent = 10f;
    public float slowMultiplier = 0.5f, moodHappyUntil = 0.5f, moodNeutralUntil = 1f;
}
[Serializable] public class BuffParams { public float defaultSeconds = 10f; }
[Serializable] public class StageParams
{
    public float[] patienceMultiplier = { 1f, 0.9f, 0.85f, 0.78f, 0.7f };
    public int[] classicTarget = { 150, 250, 350, 480, 620 };
}
[Serializable] public class EndlessParams { public int baseTarget = 150; public float growth = 1.25f; }
[Serializable] public class SceneParams
{
    public float backdropY = 7f;          // world height of the painted background. Higher = the picture moves up, the road drops toward the customers.
    public float sleepHeight = 1.2f;      // win screen: height of the sleeping-tiger picture in world units
    public float sleepX = 0f, sleepZ = -6f;   // win screen: where the bed stands. Low and near the camera, so it sits under the menu text.
}
[Serializable] public class AudioParams { public float bgmVolume = 0.35f; }
[Serializable] public class UiParams
{
    public float pressedScale = 0.88f;    // size of a button while its key is down (1 = normal)
    public float pressMinSeconds = 0.14f; // a quick tap still shows the pressed look for at least this long
    public float pressHighlight = 7f;     // thickness of the yellow outline around a pressed button
    public float recipeCardSize = 120f;   // size of each food picture in the order strip (reference pixels, canvas is 1920x1080)
    public float recipeCardGap = 6f;      // space between pictures
    public float recipePadding = 9f;      // space between the pictures and the edge of the strip
    public float recipeCorner = 22f;      // corner radius of the strip
    public float recipeBoxBottom = 0.262f; // screen height of the strip's bottom edge (0.25 is the top of the button row)
    public float bubbleRowY = 0.755f;     // screen height of the row of order bubbles (0 = bottom, 1 = top). The top bar occupies 0.85 to 1.
}

[Serializable]
public class GameParams
{
    public RoundParams round = new RoundParams();
    public MovementParams movement = new MovementParams();
    public ScoringParams scoring = new ScoringParams();
    public BuffParams buff = new BuffParams();
    public StageParams stages = new StageParams();
    public EndlessParams endless = new EndlessParams();
    public SceneParams scene = new SceneParams();
    public UiParams ui = new UiParams();
    public AudioParams audio = new AudioParams();

    public static GameParams Load()
    {
        var ta = Resources.Load<TextAsset>("game-params");
        if (ta == null) { Debug.LogWarning("game-params.json not found, using built-in defaults"); return new GameParams(); }
        try { return JsonUtility.FromJson<GameParams>(ta.text) ?? new GameParams(); }
        catch (Exception e) { Debug.LogError("game-params.json is invalid, using defaults: " + e.Message); return new GameParams(); }
    }
}

// Every piece of player-facing text, loaded from Resources/game-text.json.
// Strings can contain {placeholders}; Fmt() fills them in.
[Serializable] public class MenuText
{
    public string classic = "Classic  (Stage {stage}: {stageName})", endless = "Endless  (Best: {best})";
    public string help = "How to play";
    public string footer = "Up / Down to move    Enter to select    Backspace to go back";
}
[Serializable] public class HelpText
{
    public string title = "HOW TO PLAY", back = "Back";
    public string[] lines = {
        "Match the food in the customer's bubble.",
        "Press the key under each food: Q W E R   U I O P.",
        "The food on each button changes for every customer, so read the pictures!",
        "Finish the order and it is served automatically.",
        "G throws away your pick (costs points).   Backspace pauses.",
        "Be quick and keep the order for bonus points. Don't keep customers waiting!"
    };
}
[Serializable] public class HudText
{
    public string score = "Score {score} / {target}", scoreEndless = "Score {score} / {target}   (Total {total})";
    public string stageClassic = "Stage {stage}: {stageName}", stageEndless = "Endless - Round {round}";
    public string doublePoints = "DOUBLE POINTS  {seconds}s", waiting = "Waiting for customer...";
    public string wrongIngredient = "Wrong ingredient!", leftAngry = "Left angry!", zeroPoints = "0";
    public string plusPoints = "+{points}", plusPointsDoubled = "+{points}  x2", plusPointsBuff = "+{points}   DOUBLE POINTS!";
}
[Serializable] public class PauseText
{
    public string title = "PAUSED", resume = "Resume", reset = "Reset stage", endMode = "End mode";
    public string resetConfirmTitle = "Reset this stage?", resetConfirmSub = "Your score for this stage will be lost.";
    public string endConfirmTitle = "End this mode?", endConfirmSub = "You will go to Game Over.";
    public string no = "No, go back", yes = "Yes";
}
[Serializable] public class ResultText
{
    public string gameOver = "GAME OVER", gameOverClassic = "Score: {score}", gameOverEndless = "Total score: {total}";
    public string win = "YOU WIN!", winSub = "Every stage cleared. {scoreLine}";
    public string stageCleared = "STAGE CLEARED", timesUp = "TIME'S UP", roundCleared = "ROUND CLEARED";
    public string scoreLine = "Score {score} / {target}", scoreLineTotal = "{scoreLine}    Total: {total}";
    public string nextStage = "Next: {stageName}", nextRound = "Next round (target {target})";
    public string tryAgain = "Try again", mainMenu = "Main menu";
}

[Serializable]
public class GameText
{
    public string gameTitle = "NASI KANDAR RUSH", tagline = "Serve the right food to Malaysia's hungriest animals!";
    public string wallSign = "NASI KANDAR", exitSign = "EXIT";
    public string[] stageNames = { "Breakfast", "Brunch", "Lunch", "Dinner", "Late Night Supper" };
    public MenuText menu = new MenuText();
    public HelpText help = new HelpText();
    public HudText hud = new HudText();
    public PauseText pause = new PauseText();
    public ResultText result = new ResultText();

    public static GameText Load()
    {
        var ta = Resources.Load<TextAsset>("game-text");
        if (ta == null) { Debug.LogWarning("game-text.json not found, using built-in defaults"); return new GameText(); }
        try { return JsonUtility.FromJson<GameText>(ta.text) ?? new GameText(); }
        catch (Exception e) { Debug.LogError("game-text.json is invalid, using defaults: " + e.Message); return new GameText(); }
    }

    public string StageName(int stage) { return stageNames[Mathf.Clamp(stage - 1, 0, stageNames.Length - 1)]; }

    // Fmt("Score {score}", "score", 10) -> "Score 10". Pass alternating name, value pairs.
    public static string Fmt(string template, params object[] pairs)
    {
        for (int i = 0; i + 1 < pairs.Length; i += 2)
            template = template.Replace("{" + pairs[i] + "}", Convert.ToString(pairs[i + 1], System.Globalization.CultureInfo.InvariantCulture));
        return template;
    }
}
