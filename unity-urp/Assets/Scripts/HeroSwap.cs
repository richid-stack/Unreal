using UnityEngine;

// Puts the chosen hero's body on the player before anything else looks at it.
[DefaultExecutionOrder(-1000)]
public class HeroSwap : MonoBehaviour
{
    public const string Key = "hero";
    public GameObject[] body;      // what the scene was built with: skeleton and skin
    public GameObject[] others;    // the other heroes, switched off, in menu order after the first
    public Avatar[] avatars;       // one for each of 'others'

    void Awake()
    {
        int pick = PlayerPrefs.GetInt(Key, 0) - 1;
        if (pick >= 0 && pick < others.Length && others[pick])
        {
            foreach (var part in body) if (part) DestroyImmediate(part);
            var from = others[pick].transform;
            while (from.childCount > 0)
            {
                var child = from.GetChild(0);
                child.SetParent(transform, false);
                child.gameObject.layer = gameObject.layer;
            }
            var animator = GetComponent<Animator>();
            animator.avatar = avatars[pick];
            animator.Rebind();
        }
        foreach (var o in others) if (o) Destroy(o);
    }
}
