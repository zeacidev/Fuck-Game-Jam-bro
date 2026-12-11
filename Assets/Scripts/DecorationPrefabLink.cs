using UnityEngine;

/// <summary>
/// Added automatically (by the DecorationPrefabLinker editor script) to every JuleDekoration that is part of a prefab.
/// Remembers which object is the prefab root, because prefab info isn't available in a build.
/// BatSwing destroys this target instead of only the part it hit.
/// </summary>
public class DecorationPrefabLink : MonoBehaviour
{
    public GameObject target;
}
