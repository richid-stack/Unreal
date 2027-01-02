using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// The front screen: pick who goes and where.
public class Menu : MonoBehaviour
{
    public GameObject[] heroes;
    public string[] heroNames, heroLines;
    public Button previous, next, start;
    public Button[] missions;
    public Text nameText, lineText, loading;
    public string[] scenes;
    int hero, mission;

    void Start()
    {
        Time.timeScale = 1;
        Input.simulateMouseWithTouches = true;   // the game turns this off; the buttons here need it
        hero = Mathf.Clamp(PlayerPrefs.GetInt(HeroSwap.Key, 0), 0, heroes.Length - 1);
        mission = Mathf.Clamp(PlayerPrefs.GetInt("mission", 0), 0, missions.Length - 1);
        previous.onClick.AddListener(() => Choose(hero - 1));
        next.onClick.AddListener(() => Choose(hero + 1));
        for (int i = 0; i < missions.Length; i++) { int at = i; missions[i].onClick.AddListener(() => Where(at)); }
        start.onClick.AddListener(Go);
        Choose(hero); Where(mission);
    }

    void Choose(int to)
    {
        hero = (to + heroes.Length) % heroes.Length;
        for (int i = 0; i < heroes.Length; i++) heroes[i].SetActive(i == hero);
        nameText.text = heroNames[hero];
        lineText.text = heroLines[hero];
        PlayerPrefs.SetInt(HeroSwap.Key, hero);
    }

    void Where(int to)
    {
        mission = to;
        for (int i = 0; i < missions.Length; i++)
            missions[i].image.color = i == to ? new Color(0.62f, 0.06f, 0.04f, 0.95f) : new Color(0, 0, 0, 0.6f);
        PlayerPrefs.SetInt("mission", to);
    }

    void Go()
    {
        PlayerPrefs.Save();
        if (!Application.CanStreamedLevelBeLoaded(scenes[mission])) { loading.text = "NOT IN THIS BUILD"; return; }
        loading.text = "LOADING";
        SceneManager.LoadSceneAsync(scenes[mission]);
    }
}
