using UnityEngine;

// One piece of evidence. A locked one opens only when the clue that gives the combination is found.
public class Clue : MonoBehaviour
{
    public string title;
    [TextArea] public string text;
    public bool locked;
    [System.NonSerialized] public bool found;
}
