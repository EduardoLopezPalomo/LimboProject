using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;

public class TutorialManager : MonoBehaviour
{
    public static TutorialManager Instance;

    [System.Serializable]
    public class TutorialUI
    {
        public string tutorialID;       // ID or name to identify the tutorial
        public GameObject panel;        // UI panel you want to show
        public Image tutorialImage;     // reference to the image inside the panel
        public TMP_Text tutorialText;   // reference to the text inside the panel
    }

    public List<TutorialUI> tutorialUIs;

    private bool showTutorial = true;


    private void Awake()
    {
        if (Instance == null)
            Instance = this;
        else
            Destroy(gameObject);

        // Hide all panels at startup
        foreach (var t in tutorialUIs)
        {
            t.panel.SetActive(false);
        }
    }

    private void Start()
    {
        RevertToSave();
    }

    public void RevertToSave()
    {
        SettingsData data = SaveSystem.LoadSettingsData();

        if (data == null) return;

        InterfaceData interfaceData = data.interfaceData;

        if (interfaceData == null) return;

        showTutorial = interfaceData.showTutorial;
    }

    public void ShowTutorial(string tutorialID, Sprite image, string text)
    {
        if (!showTutorial) return;

        TutorialUI tutorialUI = tutorialUIs.Find(t => t.tutorialID == tutorialID);

        if (tutorialUI != null)
        {
            tutorialUI.panel.SetActive(true);
            tutorialUI.tutorialImage.sprite = image;
            tutorialUI.tutorialText.text = text;
        }
        else
        {
            Debug.LogWarning("No panel found for tutorialID: " + tutorialID);
        }
    }


    public void HideTutorial(string tutorialID)
    {
        TutorialUI tutorialUI = tutorialUIs.Find(t => t.tutorialID == tutorialID);
        if (tutorialUI != null)
        {
            tutorialUI.panel.SetActive(false);
        }
    }

}
