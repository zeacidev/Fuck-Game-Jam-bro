using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

/// <summary>
/// Runs when you press Play and when you build. Finds every JuleDekoration that is part of a prefab
/// and records its outermost prefab root on a DecorationPrefabLink, so hitting one part destroys the whole prefab.
/// It only touches the running/built copy of the scene, never your saved scene.
/// </summary>
public static class DecorationPrefabLinker
{
    [PostProcessScene]
    public static void Link()
    {
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!t.CompareTag("JuleDekoration")) continue;
            if (!PrefabUtility.IsPartOfPrefabInstance(t.gameObject)) continue;

            GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(t.gameObject);
            if (root == null || root == t.gameObject) continue;

            var link = t.GetComponent<DecorationPrefabLink>();
            if (link == null) link = t.gameObject.AddComponent<DecorationPrefabLink>();
            link.target = root;
        }
    }
}
