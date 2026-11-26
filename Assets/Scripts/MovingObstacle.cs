using UnityEngine;

/// <summary>
/// Ide-oda mozgo akadaly (x tengely menten), a TrainingArea lokalis koordinatairendszereben.
/// Kinematikus Rigidbody-val mozog, igy az agens OnCollisionEnter-je eszleli az utkozest.
/// Az agens minden epizod elejen ResetObstacle-t hiv: uj sav, uj sebesseg, uj kezdofazis.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class MovingObstacle : MonoBehaviour
{
    public float range = 8f;      // ennyire mehet el a kozepponttol x iranyban
    public float minSpeed = 1.5f;
    public float maxSpeed = 3f;

    Rigidbody rb;
    float speed;
    float laneZ;
    float travelled;
    float height;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        height = transform.localPosition.y;
        speed = Random.Range(minSpeed, maxSpeed);
    }

    public void ResetObstacle(float newLaneZ)
    {
        laneZ = newLaneZ;
        speed = Random.Range(minSpeed, maxSpeed);
        travelled = Random.Range(0f, 4f * range); // veletlen kezdohely es irany
        Vector3 local = LocalPosition();
        transform.localPosition = local;
        rb.position = transform.position;
    }

    void FixedUpdate()
    {
        travelled += speed * Time.fixedDeltaTime;
        Vector3 world = transform.parent != null
            ? transform.parent.TransformPoint(LocalPosition())
            : LocalPosition();
        rb.MovePosition(world);
    }

    Vector3 LocalPosition()
    {
        float x = Mathf.PingPong(travelled, 2f * range) - range;
        return new Vector3(x, height, laneZ);
    }
}
