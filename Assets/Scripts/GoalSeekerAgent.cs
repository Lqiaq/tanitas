using System.Collections.Generic;
using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Celkereso agens: el kell jutnia a zold celhoz ugy, hogy nem utkozik falnak vagy akadalynak.
///
/// Megfigyeles: RayPerceptionSensor3D (kulon komponens) + 6 vektoros ertek (lasd CollectObservations).
/// Akcio: 3 folytonos ertek [-1, 1]: elore/hatra, oldalazas, forgas.
/// Jutalom: +1 cel, -0.5 utkozes, -1/MaxStep minden lepesben, + opcionalis tavolsag-alapu shaping.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class GoalSeekerAgent : Agent
{
    [Header("Palya elemei (a TrainingArea gyerekei)")]
    public Transform target;
    public Transform[] staticObstacles;
    public MovingObstacle movingObstacle;

    [Header("Mozgas")]
    public float moveSpeed = 4f;
    public float turnSpeed = 180f;

    [Header("Palya")]
    [Tooltip("A spawn pontok ennyire lehetnek a kozepponttol (x es z iranyban).")]
    public float spawnRange = 8f;
    [Tooltip("Ket spawnolt objektum kozotti minimalis tavolsag.")]
    public float minSpawnDistance = 2.5f;

    [Header("Jutalmak")]
    public float goalReward = 1f;
    public float collisionPenalty = -0.5f;
    public bool useDistanceShaping = true;
    public float distanceShapingScale = 0.05f;

    const float MaxDistance = 24f; // kb. a palya atloja, normalizalashoz

    Rigidbody rb;
    float previousDistance;
    bool episodeResolved = true;   // vege lett-e az epizodnak cellal vagy utkozessel
    readonly List<Vector3> usedPositions = new List<Vector3>();

    public override void Initialize()
    {
        rb = GetComponent<Rigidbody>();
    }

    public override void OnEpisodeBegin()
    {
        // Ha az elozo epizod idotullepessel ert veget, az kudarcnak szamit a statisztikaban.
        if (!episodeResolved)
            Academy.Instance.StatsRecorder.Add("GoalSeeker/SuccessRate", 0f);
        episodeResolved = false;

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        usedPositions.Clear();

        // 1. A mozgo akadaly savja (z koordinata), ide nem tehetunk mast.
        float laneZ = 0f;
        if (movingObstacle != null)
        {
            laneZ = Random.Range(-spawnRange * 0.6f, spawnRange * 0.6f);
            movingObstacle.ResetObstacle(laneZ);
        }

        // 2. Agens, cel, statikus akadalyok veletlen, egymast nem fedo helyre.
        PlaceRandomly(transform, laneZ);
        transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        rb.position = transform.position;
        rb.rotation = transform.rotation;

        PlaceRandomly(target, laneZ);
        foreach (var obstacle in staticObstacles)
            PlaceRandomly(obstacle, laneZ);

        previousDistance = DistanceToTarget();
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        // A cel iranya es tavolsaga az agens sajat koordinatarendszereben (3 ertek)
        Vector3 toTarget = transform.InverseTransformDirection(target.position - transform.position);
        sensor.AddObservation(toTarget.x / MaxDistance);
        sensor.AddObservation(toTarget.z / MaxDistance);
        sensor.AddObservation(toTarget.magnitude / MaxDistance);

        // Az agens sebessege lokalisan (2 ertek)
        Vector3 localVelocity = transform.InverseTransformDirection(rb.linearVelocity);
        sensor.AddObservation(localVelocity.x / moveSpeed);
        sensor.AddObservation(localVelocity.z / moveSpeed);

        // Az agens elfordulasa (1 ertek)
        sensor.AddObservation(transform.localEulerAngles.y / 360f);
        // Osszesen 6 -> Behavior Parameters / Vector Observation Space Size = 6
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        var a = actions.ContinuousActions;
        float forward = Mathf.Clamp(a[0], -1f, 1f);
        float strafe = Mathf.Clamp(a[1], -1f, 1f);
        float turn = Mathf.Clamp(a[2], -1f, 1f);

        Vector3 move = (transform.forward * forward + transform.right * strafe);
        if (move.sqrMagnitude > 1f) move.Normalize();
        rb.linearVelocity = new Vector3(move.x * moveSpeed, 0f, move.z * moveSpeed);

        Quaternion deltaRotation = Quaternion.Euler(0f, turn * turnSpeed * Time.fixedDeltaTime, 0f);
        rb.MoveRotation(rb.rotation * deltaRotation);

        // Idobuntetes: gyors megoldasra osztonoz
        if (MaxStep > 0) AddReward(-1f / MaxStep);

        // Tavolsag-alapu shaping: jutalom a celhoz valo kozeledesert (tavolodasert ugyanannyi buntetes)
        float distance = DistanceToTarget();
        if (useDistanceShaping)
            AddReward((previousDistance - distance) * distanceShapingScale);
        previousDistance = distance;

        // Biztonsagi halo: ha valahogy leesne a palyarol
        if (transform.localPosition.y < -1f)
            Finish(collisionPenalty, false);
    }

    /// <summary>Billentyuzetes iranyitas teszteleshez (Behavior Type = Heuristic Only).
    /// W/S: elore/hatra, Q/E: oldalazas, A/D: forgas.</summary>
    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var a = actionsOut.ContinuousActions;
        a[0] = 0f; a[1] = 0f; a[2] = 0f;
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb == null) return;
        if (kb.wKey.isPressed) a[0] += 1f;
        if (kb.sKey.isPressed) a[0] -= 1f;
        if (kb.eKey.isPressed) a[1] += 1f;
        if (kb.qKey.isPressed) a[1] -= 1f;
        if (kb.dKey.isPressed) a[2] += 1f;
        if (kb.aKey.isPressed) a[2] -= 1f;
#else
        if (Input.GetKey(KeyCode.W)) a[0] += 1f;
        if (Input.GetKey(KeyCode.S)) a[0] -= 1f;
        if (Input.GetKey(KeyCode.E)) a[1] += 1f;
        if (Input.GetKey(KeyCode.Q)) a[1] -= 1f;
        if (Input.GetKey(KeyCode.D)) a[2] += 1f;
        if (Input.GetKey(KeyCode.A)) a[2] -= 1f;
#endif
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Target"))
            Finish(goalReward, true);
    }

    void OnCollisionEnter(Collision collision)
    {
        if (collision.collider.CompareTag("Wall") || collision.collider.CompareTag("Obstacle"))
            Finish(collisionPenalty, false);
    }

    void Finish(float reward, bool success)
    {
        if (episodeResolved) return; // egy lepesben tobb esemeny is johet, csak egyszer szamoljuk
        episodeResolved = true;
        AddReward(reward);
        Academy.Instance.StatsRecorder.Add("GoalSeeker/SuccessRate", success ? 1f : 0f);
        EndEpisode();
    }

    float DistanceToTarget()
    {
        Vector3 d = target.localPosition - transform.localPosition;
        d.y = 0f;
        return d.magnitude;
    }

    /// <summary>Veletlen hely a palyan, ami nincs tul kozel a mar lerakott objektumokhoz
    /// es a mozgo akadaly savjahoz. Az objektum magassaga (y) nem valtozik.</summary>
    void PlaceRandomly(Transform t, float laneZ)
    {
        Vector3 pos = Vector3.zero;
        for (int attempt = 0; attempt < 100; attempt++)
        {
            pos = new Vector3(Random.Range(-spawnRange, spawnRange), t.localPosition.y,
                              Random.Range(-spawnRange, spawnRange));

            if (movingObstacle != null && Mathf.Abs(pos.z - laneZ) < 2f) continue;

            bool ok = true;
            foreach (var used in usedPositions)
            {
                Vector2 a = new Vector2(pos.x, pos.z), b = new Vector2(used.x, used.z);
                if (Vector2.Distance(a, b) < minSpawnDistance) { ok = false; break; }
            }
            if (ok) break;
        }
        t.localPosition = pos;
        usedPositions.Add(pos);
    }
}
