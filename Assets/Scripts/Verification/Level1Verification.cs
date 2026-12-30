using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Plays Level1 from start to finish through the input router and reports what worked.
/// Started by <c>PlayModeVerifier.RunLevel1</c>. Set LEVEL1_SHOTS to a folder to also save
/// a picture at each step.
/// </summary>
public class Level1Verification : MonoBehaviour
{
    private const float TimeLimit = 150f;

    private readonly List<string> results = new List<string>();
    private PlayerController player;
    private PlayerInputRouter input;
    private ThirdPersonCamera view;
    private SpellManager spells;
    private string savedFile;
    private bool finished;

    private static string SavePath => Application.persistentDataPath + "/save.json";
    private Vector3 Position => player.transform.position;

    private void Start()
    {
        DontDestroyOnLoad(gameObject);
        savedFile = File.Exists(SavePath) ? File.ReadAllText(SavePath) : null;
        StartCoroutine(Watchdog());
        StartCoroutine(Play());
    }

    private IEnumerator Watchdog()
    {
        yield return new WaitForSecondsRealtime(TimeLimit);
        Check("finished in time", false, $"stopped at {(player != null ? Position.ToString() : "scene change")}");
        Finish();
    }

    private void Finish()
    {
        if (finished) return;
        finished = true;
        if (savedFile != null) File.WriteAllText(SavePath, savedFile);
        else SaveManager.DeleteSave();
        results.Add("COMPLETE");
        File.WriteAllLines(RuntimeVerificationHarness.ResultPath, results);
    }

    private void Check(string what, bool pass, string detail = "")
    {
        results.Add($"{(pass ? "PASS" : "FAIL")} [Level1] {what} {detail}");
        Debug.Log("[LEVEL1] " + results[results.Count - 1]);
    }

    private IEnumerator Play()
    {
        yield return null;
        player = FindFirstObjectByType<PlayerController>();
        input = player.GetComponent<PlayerInputRouter>();
        spells = player.GetComponent<SpellManager>();
        view = FindFirstObjectByType<ThirdPersonCamera>();
        yield return new WaitForSeconds(1f);

        PuzzleMover bridge = Mover("Bridge");
        SpellTarget[] crystals = Array.FindAll(FindObjectsByType<SpellTarget>(FindObjectsSortMode.None), t => t.name == "Crystal");
        Array.Sort(crystals, (a, b) => a.transform.position.z.CompareTo(b.transform.position.z));

        Check("the wizard stands on the counter at half size",
            player.IsGrounded && Mathf.Abs(Position.y - 0.25f) < 0.1f && player.transform.localScale.y == 0.5f, $"{Position}");
        input.InjectSpellSlot(1);
        Check("only the attack spell is available", spells.ActiveSpellIndex == 0 && spells.UnlockedSpellCount == 1, "");
        yield return Shot("1_start");
        yield return Shot("0_wizard", closeUp: true);

        // Puzzle 1. The gap must beat a sprinting jump until the crystal is lit.
        yield return Walk(0f, 9.5f);
        yield return Shot("2_gap");
        input.InjectSprint(true);
        yield return Walk(0f, 15.6f, stop: false);
        bool fell = false;
        for (float t = 0f; t < 4f && !fell; t += Time.deltaTime)
        {
            Steer(Vector2.up);
            if (player.IsGrounded) input.InjectJump();
            yield return null;
            fell = Position.y < -2f;
        }
        input.InjectSprint(false);
        input.InjectMove(Vector2.zero);
        Check("a sprint jump does not clear the first gap", fell && Position.z < 24f, $"{Position}");
        yield return new WaitForSeconds(2f);
        Check("a fall puts the wizard back on the counter", player.IsGrounded && Position.y > 0f && Position.z > 8f, $"{Position}");

        yield return Cast(crystals[0].transform.position);
        yield return Until(() => bridge.IsFullyOpen, 4f);
        Check("the crystal raises the bridge", bridge.IsFullyOpen, $"lit={crystals[0].IsOn}");
        yield return Shot("3_bridge");
        yield return Walk(0f, 25f, limit: 12f);
        Check("the bridge can be crossed", Position.z > 24.5f && Position.y > 0f, $"{Position}");

        // Puzzle 2.
        PressurePlate plate = FindFirstObjectByType<PressurePlate>();
        PickupObject cheese = FindFirstObjectByType<PickupObject>();
        PuzzleMover gate = Mover("Gate", 38.5f);
        yield return Shot("4_plate");
        yield return Walk(-2f, 25.5f);
        yield return Walk(-4f, 32f, limit: 8f);
        yield return Until(() => gate.IsFullyOpen, 3f);
        Check("standing on the plate opens the gate", gate.IsFullyOpen, $"{Position}");
        input.InjectSprint(true);
        yield return Walk(-2f, 37.2f);
        yield return Walk(-2f, 40f, limit: 1.5f);
        input.InjectSprint(false);
        Check("the gate shuts before the wizard can run through", Position.z < 38.5f, $"{Position}");

        yield return Walk(2f, 27f);
        yield return Walk(5f, 28.5f, jump: true, limit: 4f);
        yield return Walk(5.5f, 32.3f, jump: true, limit: 4f);
        yield return Walk(2.9f, 33.5f, jump: true, limit: 4f);
        Check("the burger stairs can be climbed", Position.y > 2.8f, $"{Position}");
        yield return Look(cheese.transform.position);
        yield return Shot("5_cheese");
        input.InjectInteract();
        yield return null;
        Check("the cheese can be picked up", cheese.IsHeld, "");
        yield return Walk(-4f, 29.3f, limit: 8f);
        yield return Look(new Vector3(-4f, 0f, 32f));
        yield return Walk(-4f, 31f);
        input.InjectInteract();
        yield return new WaitForSeconds(0.8f);
        yield return Walk(-4f, 28.5f);
        yield return new WaitForSeconds(1.5f);
        Check("the cheese holds the gate open", plate.IsOn && gate.IsFullyOpen, $"cheese={cheese.transform.position}");
        yield return Shot("6_gate_open");
        yield return Look(new Vector3(0f, 1f, 60f));
        yield return Walk(-1f, 31f);
        yield return Walk(0f, 42f, limit: 9f);
        Check("the first gate can be passed", Position.z > 41f, $"{Position}");
        if (Position.z < 41f) { Finish(); yield break; }

        // Puzzle 3.
        SequencePuzzle sequence = FindFirstObjectByType<SequencePuzzle>();
        PuzzleMover burgerGate = Mover("Gate", 50f);
        yield return Look(new Vector3(-0.5f, 1.8f, 50f));
        yield return Shot("7_burger");
        string[] order = { "lettuce_slice", "burger_cooked", "cheese_slice", "tomato_slice" };
        yield return Cast(Filling(order[0]).transform.position);
        yield return Cast(Filling(order[2]).transform.position);
        yield return new WaitForSeconds(0.8f);
        Check("a wrong filling resets the burger", !Filling(order[0]).IsOn && !Filling(order[2]).IsOn && !sequence.IsOn, "");
        foreach (string filling in order)
        {
            yield return Cast(Filling(filling).transform.position);
            Check($"{filling} lights in order", Filling(filling).IsOn, "");
        }
        yield return Until(() => burgerGate.IsFullyOpen, 3f);
        Check("the finished burger opens the gate", sequence.IsOn && burgerGate.IsFullyOpen, "");
        yield return Walk(-0.5f, 44f);
        yield return Walk(-0.5f, 53f, limit: 8f);
        Check("the second gate can be passed", Position.z > 52f, $"{Position}");
        if (Position.z < 52f) { Finish(); yield break; }

        // Puzzle 4. Let it run out once, then cross.
        PuzzleMover firstPlate = Mover("Rising Plate 1");
        Vector3 lowered = firstPlate.transform.position;
        yield return Cast(crystals[1].transform.position);
        yield return Until(() => firstPlate.IsFullyOpen, 2f);
        Check("the timed crystal raises the plates", firstPlate.IsFullyOpen, "");
        yield return Shot("8_plates");
        yield return new WaitForSeconds(11f);
        Check("the plates drop when the crystal fades", !crystals[1].IsOn && firstPlate.transform.position == lowered, "");
        for (int attempt = 0; attempt < 3 && Position.z < 72f; attempt++)
        {
            yield return Walk(1f, 54.5f);
            yield return Cast(crystals[1].transform.position);
            yield return Until(() => firstPlate.IsFullyOpen, 2f);
            foreach (Vector2 stone in new[] { new Vector2(1f, 59f), new Vector2(-1f, 64f), new Vector2(1f, 69f), new Vector2(0f, 73.5f) })
            {
                yield return Hop(stone);
            }
        }
        Check("the plates can be crossed in time", Position.z > 72f && Position.y > 0f, $"{Position}");

        // Goal.
        yield return Look(new Vector3(1f, 2f, 81f));
        yield return Shot("9_goal");
        input.InjectMove(Vector2.up);
        yield return Until(() => Time.timeScale < 1f, 5f);
        input.InjectMove(Vector2.zero);
        yield return new WaitForSecondsRealtime(3f);
        Check("the wizard grows to full size", Mathf.Approximately(player.transform.localScale.y, 1f), $"size={player.transform.localScale.y}");
        Check("growing keeps the feet on the counter", Mathf.Abs(player.GetComponent<GroundChecker>().GetFeetPosition().y) < 0.7f,
            $"feet={player.GetComponent<GroundChecker>().GetFeetPosition().y:0.00}");
        yield return Shot("10_grown");
        yield return Shot("11_grown_close", closeUp: true);
        yield return Until(() => SceneManager.GetActiveScene().name == "TinyWizard", 8f);
        yield return null;
        SpellManager next = FindFirstObjectByType<SpellManager>();
        Check("the kitchen loads with a full-size wizard and all spells",
            next.transform.localScale.y == 1f && next.UnlockedSpellCount == 3, SceneManager.GetActiveScene().name);
        SaveManager.SaveData save = SaveManager.Load();
        Check("Continue leads to the new level", save != null && save.sceneName == "TinyWizard" && save.levelStart, "");
        Vector3 start = next.transform.position;
        SaveManager.ApplySave(save);
        Check("a level-start save leaves the spawn point alone", next.transform.position == start, $"{next.transform.position}");
        Finish();
    }

    // ==================================================================
    // DRIVING
    // ==================================================================

    private static PuzzleMover Mover(string name, float z = float.NaN) =>
        Array.Find(FindObjectsByType<PuzzleMover>(FindObjectsSortMode.None),
            m => m.name == name && (float.IsNaN(z) || Mathf.Abs(m.transform.position.z - z) < 1f));

    private static SpellTarget Filling(string ingredient) =>
        GameObject.Find("Filling food_ingredient_" + ingredient).GetComponent<SpellTarget>();

    private static IEnumerator Until(Func<bool> done, float limit)
    {
        for (float t = 0f; t < limit && !done(); t += Time.unscaledDeltaTime) yield return null;
    }

    private IEnumerator Walk(float x, float z, bool jump = false, bool stop = true, float limit = 6f)
    {
        Vector2 target = new Vector2(x, z);
        for (float t = 0f; t < limit; t += Time.deltaTime)
        {
            Vector2 to = target - new Vector2(Position.x, Position.z);
            if (to.magnitude < 0.2f) break;
            Steer(to);
            if (jump && player.IsGrounded) input.InjectJump();
            yield return null;
        }
        if (stop) yield return Halt();
    }

    /// <summary>Runs to the edge, jumps once, and lands on the next stone.</summary>
    private IEnumerator Hop(Vector2 stone)
    {
        yield return null;
        bool jumped = false;
        float startZ = Position.z;
        for (float t = 0f; t < 4f; t += Time.deltaTime)
        {
            Vector2 to = stone - new Vector2(Position.x, Position.z);
            if (to.magnitude < 0.3f) break;
            Steer(to);
            if (!jumped && player.IsGrounded && Position.z > startZ + 0.9f)
            {
                input.InjectJump();
                jumped = true;
            }
            yield return null;
        }
        yield return Halt();
        yield return Until(() => player.IsGrounded, 1.5f);
    }

    private void Steer(Vector2 world)
    {
        Vector3 local = Quaternion.Euler(0f, -view.Yaw, 0f) * new Vector3(world.x, 0f, world.y);
        input.InjectMove(new Vector2(local.x, local.z).normalized);
    }

    private IEnumerator Halt()
    {
        input.InjectMove(Vector2.zero);
        yield return new WaitForSeconds(0.3f);
    }

    private IEnumerator Look(Vector3 target)
    {
        Transform pivot = view.transform.parent;
        for (int i = 0; i < 40; i++)
        {
            Vector3 to = Quaternion.LookRotation(target - pivot.position).eulerAngles;
            float yaw = Mathf.DeltaAngle(view.Yaw, to.y);
            float pitch = Mathf.DeltaAngle(view.Pitch, to.x);
            input.InjectLook(new Vector2(yaw / 0.15f, -pitch / 0.12f), pointer: true);
            yield return null;
        }
        input.InjectLook(Vector2.zero);
        yield return new WaitForSeconds(0.2f);
    }

    private IEnumerator Cast(Vector3 target)
    {
        yield return Look(target);
        input.InjectCastSpell();
        yield return new WaitForSeconds(0.1f + (target - Position).magnitude / 25f + 0.6f);
    }

    private IEnumerator Shot(string name, bool closeUp = false)
    {
        string folder = Environment.GetEnvironmentVariable("LEVEL1_SHOTS");
        if (string.IsNullOrEmpty(folder)) yield break;

        yield return new WaitForSecondsRealtime(0.3f);
        Camera cam = view.GetComponent<Camera>();
        if (closeUp)
        {
            // The follow camera puts itself back on the next frame.
            cam.transform.position = Position + (player.transform.forward * 1.8f + Vector3.up + player.transform.right) * player.transform.localScale.y;
            cam.transform.LookAt(Position + Vector3.up * (0.4f * player.transform.localScale.y));
        }
        List<Canvas> canvases = new List<Canvas>();
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            // An overlay canvas is not drawn into a texture, so borrow the camera for it.
            if (canvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 0.1f;
            canvases.Add(canvas);
        }

        RenderTexture texture = new RenderTexture(1280, 720, 24);
        cam.targetTexture = texture;
        Canvas.ForceUpdateCanvases();
        cam.Render();
        RenderTexture.active = texture;
        Texture2D image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0f, 0f, 1280f, 720f), 0, 0);
        File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
        RenderTexture.active = null;
        cam.targetTexture = null;
        foreach (Canvas canvas in canvases) canvas.renderMode = RenderMode.ScreenSpaceOverlay;
    }
}
