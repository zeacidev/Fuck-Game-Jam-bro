using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// Shared pathfinding for all enemies. The navmesh is built from the level's colliders when first needed.
public static class EnemyNav
{
    const float AgentRadius = 0.65f; // how much room enemies keep around obstacles
    static NavMeshDataInstance navMesh;
    static int builtScene;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { if (navMesh.valid) navMesh.Remove(); builtScene = 0; }

    public static void Build()
    {
        int scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
        if (builtScene == scene && navMesh.valid) return;
        builtScene = scene;
        if (navMesh.valid) navMesh.Remove();

        var bounds = new Bounds(Vector3.zero, Vector3.one * 2000f);
        var sources = new List<NavMeshBuildSource>();
        NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
        sources.RemoveAll(s =>
        {
            var c = s.component as Collider;
            return c != null && (c.isTrigger || c.attachedRigidbody != null || c is CharacterController ||
                   c.GetComponentInParent<FirstPersonController>() != null || c.GetComponentInParent<BattleBus>() != null ||
                   c.CompareTag("JuleDekoration"));
        });
        AddDecorationObstacles();
        var settings = NavMesh.GetSettingsByIndex(0);
        settings.agentRadius = AgentRadius;
        settings.agentClimb = 0.3f; // the fence rails are ~0.7 high, the default step (0.75) walks over them
        navMesh = NavMesh.AddNavMeshData(NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity));
    }

    // Decorations are cut out of the navmesh only while they are standing:
    // deactivating one removes its obstacle, and putting it back adds it again
    static void AddDecorationObstacles()
    {
        foreach (var box in Object.FindObjectsByType<BoxCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!box.CompareTag("JuleDekoration") || box.GetComponent<NavMeshObstacle>() != null) continue;
            var obstacle = box.gameObject.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = box.center;
            obstacle.size = box.size;
            obstacle.carving = true;
        }
    }

    static bool OnMesh(Vector3 position, out Vector3 point)
    {
        // Start from the ground under the position, so roofs and fence tops aren't picked
        if (Physics.Raycast(position + Vector3.up * 0.2f, Vector3.down, out var ground, 10f, ~0, QueryTriggerInteraction.Ignore) &&
            ground.collider.attachedRigidbody == null && !(ground.collider is CharacterController) &&
            ground.collider.GetComponentInParent<FirstPersonController>() == null)
            position = ground.point;
        else position += Vector3.down;
        bool found = NavMesh.SamplePosition(position, out var hit, 4f, NavMesh.AllAreas);
        point = hit.position;
        return found;
    }

    /// True if you can walk in a straight line between the two points
    public static bool ClearLine(Vector3 from, Vector3 to)
    {
        Build();
        if (!OnMesh(from, out var a) || !OnMesh(to, out var b)) return true;
        return !NavMesh.Raycast(a, b, out _, NavMesh.AllAreas);
    }

    /// Remembers one enemy's path
    public class Follower
    {
        NavMeshPath path;
        int corner;
        float repathAt;

        /// Flat direction to walk in to get from 'from' to 'to'
        public Vector3 Direction(Vector3 from, Vector3 to)
        {
            Build();
            if (path == null) path = new NavMeshPath();
            if (Time.time >= repathAt)
            {
                repathAt = Time.time + Random.Range(0.3f, 0.5f);
                corner = 1;
                path.ClearCorners();
                if (OnMesh(from, out var a) && OnMesh(to, out var b))
                    NavMesh.CalculatePath(a, b, NavMesh.AllAreas, path);
            }

            var corners = path.corners;
            while (corner < corners.Length - 1 && Flat(corners[corner] - from).magnitude < 0.6f) corner++;
            Vector3 goal = corner < corners.Length ? corners[corner] : to; // no path: head straight there
            Vector3 dir = Flat(goal - from);
            if (dir.magnitude < 0.3f) dir = Flat(to - from);
            return dir.normalized;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}
