using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Test automatique des parcours (argument -testparcours) : un joueur piloté par script suit chaque
/// section (sauts, glissades, escalade, course sur les murs) et note les checkpoints atteints ou ratés.
/// </summary>
public class ParkourTest : MonoBehaviour
{
    public TagGameManager manager;

    /// <summary>Point de passage : S = sprint, J = saut à l'arrivée, C = accroupi/glissade jusqu'au point, Wn = vitesse réduite.</summary>
    struct Step
    {
        public Vector2 p;
        public bool sprint, jump, crouch;
        public float speed;
    }

    class ScriptedInput : PlayerInputSource
    {
        public override bool UsesMouse => false;
        public override string Label => "Script";
        public override void Poll(float dt) { }
    }

    static List<Step>[] Script(int mapId, out Vector2 offset)
    {
        string[][] segs;
        if (mapId == 5)
        {
            offset = new Vector2(0f, -93f);
            segs = new[]
            {
                new[] { "0,-1", "0,5.6,J", "0,13.2,J", "0,20.2,J", "0,27.2,J", "0,33", "0,37.5,C", "0,40.8" },
                new[] { "0,43.35,J", "0.8,49,S", "0.8,53.7,SJ", "0.8,68.5,S", "-0.8,74.3" },
                new[] { "-0.8,77.3,S", "-0.8,80,SC", "-0.8,88.7,SCJ", "-0.8,99,S", "-0.8,102.5" },
                new[] { "0,105.2,J", "0,109.2,J", "0,112.3" },
                new[] { "-1.1,113.2,J", "-1.1,119,S", "-1.1,119.7,SJ", "-1.1,134,SJ", "0.9,146,S", "0.6,149.5,S", "0,155.2" },
                new[] { "0,159.5,W0.6", "0,174.5,W0.6", "0,176.8", "0,180,C", "0,181.6", "0,184,C", "0,185.2,J", "0,192" },
            };
        }
        else if (mapId == 11)
        {
            offset = new Vector2(0f, -138f);
            segs = new[]
            {
                new[] { "0,-2", "0,-0.15,J", "0,6.85,J", "0,13.85,J", "0,20.85,J", "0,27.3" },
                new[] { "0,28.5", "0,31.5,C", "0,37.35,J", "0.8,43,S", "0.8,47.7,SJ", "0.8,62.5,S", "-0.8,67.6" },
                new[] { "-0.8,71.3,S", "-0.8,74,SC", "-0.8,82.7,SCJ", "-0.8,92", "-0.8,93.5" },
                new[] { "0,98.8,SJ", "0,125,S", "0,130.5" },
                new[] { "0,134,S", "0,143", "0,145.5" },
                new[] { "0,150,S", "0,169,S", "0,171.85,SJ", "0,187.5" },
                new[] { "-1.1,195,S", "-1.1,199.7,SJ", "-1.1,213,SJ", "0.9,222,S", "0.6,225,S", "0,229.5" },
                new[] { "0,233.7,J", "0,240.7,J", "0,247.7,J", "0,254.7,J", "0,261.7,J", "0,268.5" },
                new[] { "0,279.35,J", "0,285.5" },
            };
        }
        else if (mapId == 9)
        {
            offset = new Vector2(0f, -95f);
            segs = new[]
            {
                new[] { "0,-2", "0,3.85,J", "0,10.3" },
                new[] { "0,15.85,SJ", "0,24.8" },
                new[] { "0,27,S", "0,31.5,SC", "0,35.3,J", "0,38.8" },
                new[] { "0,45.35,J", "0,48.8" },
                new[] { "0.8,51,S", "0.8,53.85,SJ", "0.8,64.5,S", "-0.8,67.3" },
                new[] { "-1.1,70,S", "-1.1,73.85,SJ", "-1.1,86,SJ", "0.9,92.5,S", "0,95.3" },
                new[] { "0,99,S", "0,102.85,SJ", "0,113.3" },
                new[] { "0,117,S", "0,126", "0,127.3" },
                new[] { "0,130.3,SJ", "0,155,S", "0,163.3" },
                new[] { "0,170,S", "0,190", "0,195.5" },
            };
        }
        else if (mapId == 8)
        {
            offset = new Vector2(-52f, -49f);
            segs = new[]
            {
                new[] { "0,-2", "0,3.85,SJ", "0,12.5" },
                new[] { "0,14,S", "0,18.2,SC", "0,19.3,SJ", "0,39,S", "0,45.5" },
                new[] { "9,46,S", "11.3,46,J", "16.5,46" },
                new[] { "19,44.6,S", "19.9,44.6,SJ", "34,44.6,SJ", "44,47,S", "47.5,46" },
                new[] { "50,46,S", "62,46", "63.5,46" },
                new[] { "66.5,46,SJ", "91,46,S", "100,46,S", "101.5,46" },
                new[] { "103.5,50,S", "103.5,56,S", "103.5,69.5,S", "103.5,71.85,SJ", "103.5,86.5" },
                new[] { "103.5,88.5", "103.5,91.5,C", "103.5,99.3,J", "103.5,104.5" },
            };
        }
        else if (mapId == 7)
        {
            offset = new Vector2(0f, -84f);
            segs = new[]
            {
                new[] { "0,-2", "0,0.5,S", "0,3.85,SJ", "0,20.5" },
                new[] { "0,22.3,SJ", "0,49,S", "0,55.5" },
                new[] { "0,57.5,S", "0,66", "0.6,68.5" },
                new[] { "0.6,70.5,S", "0.6,73.8,SJ", "0.6,95,S", "-0.85,99" },
                new[] { "-0.5,100.2,SJ", "-0.5,125,S", "0,134", "0,135.6" },
                new[] { "0,137.5,S", "0,141,SC", "0,143.85,SJ", "0,158.2" },
                new[] { "0,160.5,S", "0,170", "0,173.5" },
            };
        }
        else
        {
            offset = new Vector2(-67f, -48f);
            segs = new[]
            {
                new[] { "0,-1.5", "0,3.7,J", "0,11.7,SJ", "0,19.7,J", "0,27.7,J", "0,35.7,J", "-0.85,44.5" },
                new[] { "0.6,47.2,S", "0.6,47.9,SJ", "0.3,59,S", "-0.7,62,S", "-0.7,63.8,SJ", "-0.6,77,S", "0.85,82.5" },
                new[] { "0.85,85.3,J", "0.85,91.3,J", "0.85,99", "5.6,102" },
                new[] { "8.6,102,S", "24.6,102,SCJ", "35,102,S", "37.4,102" },
                new[] { "40,105.3,S", "43.8,105.3,SJ", "50,105.3,SJ", "58,99,S", "63.5,95.5" },
                new[] { "69.7,95,J", "75.25,95", "76.9,94.6,J", "81.75,93.5", "83.4,93.9,J", "88.25,95", "89.9,94.6,J", "94.75,93.5", "96.3,93.5,J", "101,94", "103.4,94.5" },
                new[] { "105,93.5,S", "107.2,93.5,SJ", "120,93.5,SJ", "128,95.5,SJ", "134,93.5,S", "137,94.5,S", "141.5,94.5" },
            };
        }
        var result = new List<Step>[segs.Length];
        for (int s = 0; s < segs.Length; s++)
        {
            result[s] = new List<Step>();
            foreach (var raw in segs[s])
            {
                var parts = raw.Split(',');
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                var st = new Step { p = new Vector2(float.Parse(parts[0], inv), float.Parse(parts[1], inv)), speed = 1f };
                string f = parts.Length > 2 ? parts[2] : "";
                st.sprint = f.Contains("S");
                st.jump = f.Contains("J");
                st.crouch = f.Contains("C");
                int w = f.IndexOf('W');
                if (w >= 0) st.speed = float.Parse(f.Substring(w + 1), inv);
                result[s].Add(st);
            }
        }
        return result;
    }

    static void Log(string s) => Debug.Log("[Test parcours] " + s);

    public IEnumerator Run(int[] maps)
    {
        ParkourRecords.Disabled = true;
        var savedMode = manager.Mode;
        float savedLength = manager.RoundLength;
        int savedMap = manager.MapId;
        foreach (int mapId in maps)
        {
            manager.SetMode(GameMode.Parkour);
            manager.SetMap(mapId);
            manager.RoundLength = 480f;
            manager.StartLocal(1);
            yield return null;
            var slot = manager.Locals[0];
            var input = new ScriptedInput();
            slot.input = input;
            slot.parkour.input = input;
            var runner = slot.runner;
            var segs = Script(mapId, out Vector2 off);
            Log($"===== {MapLibrary.Names[mapId]} : {manager.CheckpointCount} zones, {segs.Length} sections =====");
            yield return new WaitForSeconds(2f);
            Log($"Chrono après 2 s sans bouger : {manager.RaceTime(runner):0.00} s (démarré : {runner.RaceStarted})");
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-testskip") >= 0)
            {
                // Arrivée directe, sans passer par les checkpoints
                var fin = manager.CurrentMap.checkpoints[manager.CheckpointCount - 1];
                slot.parkour.Teleport(new Vector3(fin.center.x, fin.min.y + 0.05f, fin.center.z), 0f);
                yield return new WaitForSeconds(0.5f);
                Log($"RACCOURCI : arrivé {runner.Finished}, checkpoint {runner.Checkpoint}/{manager.CheckpointCount}, temps {TagGameManager.FormatRaceTime(runner.FinishTime)}");
                manager.StopSession();
                yield return new WaitForSeconds(0.5f);
                continue;
            }

            int seg = 0, step = 0, attempts = 0, fails = 0;
            bool skipped = false, restartDone = false;
            bool testRestart = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-testrestart") >= 0;
            float nextTrail = 0f;
            var trail = new List<string>();
            float jumpHeldUntil = 0f, segStart = Time.time;
            bool crouchStarted = false;
            Vector3 last = runner.transform.position;
            float deadline = Time.time + 300f;
            while (!runner.Finished && Time.time < deadline && manager.Phase == GamePhase.Playing)
            {
                yield return null;
                Vector3 pos = runner.transform.position;
                bool teleported = (pos - last).sqrMagnitude > 16f;
                if (!teleported && Time.time >= nextTrail)
                {
                    nextTrail = Time.time + 0.15f;
                    trail.Add($"({pos.x - off.x:0.0},{pos.y:0.0},{pos.z - off.y:0.0}){(slot.parkour.Crouched ? "c" : "")}{(slot.parkour.IsWallRunning ? "w" : "")}{(slot.parkour.IsGrinding ? "g" : "")}{(slot.parkour.OnIce ? "i" : "")}");
                    if (trail.Count > 10) trail.RemoveAt(0);
                }
                last = pos;

                if (runner.Checkpoint != seg)
                {
                    if (testRestart && runner.Checkpoint == 1 && !restartDone)
                    {
                        // Test du bouton Recommencer : départ, checkpoint 0, chrono à zéro
                        restartDone = true;
                        float before = manager.RaceTime(runner);
                        manager.RestartRace(slot);
                        yield return null;
                        Log($"RECOMMENCER : chrono {before:0.0} s -> {manager.RaceTime(runner):0.0} s, checkpoint {runner.Checkpoint}, distance au départ {Vector3.Distance(runner.transform.position, runner.StartPos):0.0} m");
                        seg = 0; step = 0; attempts = 0; segStart = Time.time; last = runner.transform.position;
                        continue;
                    }
                    if (runner.Checkpoint > seg && !skipped) Log($"Checkpoint {runner.Checkpoint} atteint en {Time.time - segStart:0.0} s (section {seg + 1}, essai {attempts + 1})");
                    seg = runner.Checkpoint;
                    skipped = false;
                    trail.Clear();
                    step = 0;
                    attempts = 0;
                    segStart = Time.time;
                    crouchStarted = false;
                    continue;
                }
                if (teleported || Time.time - segStart > 25f)
                {
                    attempts++;
                    Log($"Section {seg + 1} ratée (étape {step + 1}, {(teleported ? "chute" : "bloqué")}) : " + string.Join(" ", trail));
                    trail.Clear();
                    if (attempts >= 3)
                    {
                        fails++;
                        Log($"ÉCHEC de la section {seg + 1} : on passe à la suivante");
                        if (seg + 1 >= manager.CheckpointCount) break;
                        skipped = true;
                        runner.Checkpoint = Mathf.Min(seg + 1, manager.CheckpointCount - 1);
                        manager.RespawnPoint(runner, out Vector3 rp, out float ry);
                        slot.parkour.Teleport(rp, ry);
                        last = rp;
                        continue;
                    }
                    if (!teleported)
                    {
                        manager.RespawnPoint(runner, out Vector3 rp, out float ry);
                        slot.parkour.Teleport(rp, ry);
                        last = rp;
                    }
                    step = 0;
                    segStart = Time.time;
                    crouchStarted = false;
                    continue;
                }
                if (seg >= segs.Length) continue;
                var list = segs[seg];
                if (step >= list.Count) { input.Clear(); continue; }

                var st = list[step];
                Vector3 target = new Vector3(st.p.x + off.x, pos.y, st.p.y + off.y);
                Vector3 prev = step > 0 ? new Vector3(list[step - 1].p.x + off.x, pos.y, list[step - 1].p.y + off.y) : pos;
                Vector3 to = target - pos;
                to.y = 0f;
                Vector3 segDir = target - prev;
                segDir.y = 0f;
                bool reached = to.magnitude < (st.jump ? 0.15f : 0.6f) || (step > 0 && segDir.sqrMagnitude > 0.01f && Vector3.Dot(to, segDir) < 0f);

                input.Clear();
                bool jumpNow = false;
                if (reached)
                {
                    if (st.jump) { jumpNow = true; jumpHeldUntil = Time.time + 0.3f; }
                    step++;
                    crouchStarted = false;
                    if (step >= list.Count) { input.JumpDown = jumpNow; continue; }
                    st = list[step];
                    target = new Vector3(st.p.x + off.x, pos.y, st.p.y + off.y);
                    to = target - pos;
                    to.y = 0f;
                }
                input.JumpDown = jumpNow;
                float desired = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                float yaw = runner.transform.eulerAngles.y;
                input.Look = new Vector2(Mathf.DeltaAngle(yaw, desired), 0f);
                input.Move = new Vector2(0f, st.speed);
                input.Sprint = st.sprint;
                input.JumpHeld = Time.time < jumpHeldUntil;
                if (st.crouch)
                {
                    input.CrouchHeld = true;
                    if (!crouchStarted) { input.CrouchDown = true; crouchStarted = true; }
                }
            }
            Log(runner.Finished
                ? $"ARRIVÉE en {TagGameManager.FormatRaceTime(runner.FinishTime)} ({fails} section(s) sautée(s))"
                : $"PAS D'ARRIVÉE (checkpoint {runner.Checkpoint}, {fails} section(s) sautée(s))");
            manager.StopSession();
            yield return new WaitForSeconds(2f);
            Log($"Chrono après 2 s sans bouger : {manager.RaceTime(runner):0.00} s (démarré : {runner.RaceStarted})");
        }
        manager.SetMode(savedMode);
        manager.SetMap(savedMap);
        manager.RoundLength = savedLength;
        manager.SavePrefs();
        Log("Fin du test");
        Application.Quit();
    }
}
