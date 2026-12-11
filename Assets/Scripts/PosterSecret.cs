using System.Collections.Generic;
using UnityEngine;

/// Goes on the wanted poster. You place the kiss marks on the poster yourself in the editor;
/// every bat hit reveals one random kiss mark that is still hidden.
///
/// Which objects count as kiss marks:
///  - the 'reveal' object and anything in the 'kissMarks' list, and
///  - (if Auto Find By Name is on) every object in this scene whose name starts with 'KissMark',
///    so you can just duplicate the KissMark object (Ctrl+D) and move the copies around.
/// They can be left visible in the editor while you position them: all of them are hidden when the game starts.
public class PosterSecret : MonoBehaviour
{
    public GameObject reveal;

    [Tooltip("Extra kiss marks to include. Optional when Auto Find By Name is on.")]
    public GameObject[] kissMarks;

    [Tooltip("Also use every object in the scene whose name starts with the prefix below.")]
    public bool autoFindByName = true;
    public string namePrefix = "KissMark";

    readonly List<GameObject> pool = new List<GameObject>();

    void Awake()
    {
        var found = new HashSet<GameObject>();

        if (reveal != null) found.Add(reveal);

        if (kissMarks != null)
            foreach (GameObject g in kissMarks)
                if (g != null) found.Add(g);

        if (autoFindByName)
        {
            // FindObjectsOfTypeAll also finds objects that are currently inactive
            foreach (GameObject go in Resources.FindObjectsOfTypeAll<GameObject>())
            {
                if (go.scene == gameObject.scene && go != gameObject
                    && go.name.StartsWith(namePrefix, System.StringComparison.Ordinal))
                    found.Add(go);
            }
        }

        pool.AddRange(found);

        // Start with the poster clean
        foreach (GameObject g in pool) g.SetActive(false);
    }

    // Called by BatSwing (SendMessageUpwards)
    public void OnBatHit()
    {
        var hidden = new List<GameObject>();
        foreach (GameObject g in pool)
            if (g != null && !g.activeSelf) hidden.Add(g);

        if (hidden.Count == 0) return; // every mark is already showing

        hidden[Random.Range(0, hidden.Count)].SetActive(true);
    }
}
