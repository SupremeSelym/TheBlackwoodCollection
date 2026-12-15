using System.Collections.Generic;
using System.Text;

using TMPro;
using UnityEngine;


//Listens to the game clock and opens itself when the clock reaches (6:00am)

//It also keeps track of which artifacts broke containment:

//if the # of breached artifacts reaches 'Breaches To Lose' (2 by default for final build of first semester) 
//The shift will fail and otherwise will be considered a success

//Put this on an object that stays active, on canvas root and not a panel

public class EndOfShiftScreen : MonoBehaviour
{
   
    public static EndOfShiftScreen Instance { get; private set; }

    //The other scripts check this to know if the player should be frozen
    public static bool IsShowing { get; private set; }


    //The results of the last shift, for other scripts (stats, scoring, etc)
    public static bool PlayerLost { get; private set; }
    public static int BreachedCount { get; private set; }
    public static int TotalArtifacts { get; private set; }

    [Header("References")]
    [Tooltip("Leave empty to find the GameClock in the scene automatically.")]
    [SerializeField] private GameClock clock;
    [Tooltip("The whole end-of-shift panel. It starts hidden.")]
    [SerializeField] private GameObject panel;
    [SerializeField] private TMP_Text timeText;
    [Tooltip("Shows 'SHIFT COMPLETE' or 'SHIFT FAILED'.")]
    [SerializeField] private TMP_Text resultText;

    [Header("Artifacts")]
    [Tooltip("lists every artifact and whether it held or broke containment.")]
    [SerializeField] private TMP_Text artifactSummaryText;

    [Tooltip("How many breached artifacts make the player lose (2 of 4 = 2).")]
    [SerializeField] private int breachesToLose = 2;

    [Tooltip("On: an artifact that broke containment counts as a breached for the whole shift, "
        + "even if it was re-contained later. Off: only artifacts breached at 6:00 AM count.")]
    [SerializeField] private bool countRecontainedAsBreached = true;

    [Tooltip("On: the screen opens as soon as enough artifacts breach, instead of waiting for 6:00 AM.")]

    [SerializeField] private bool endShiftEarlyOnLoss = false;
    [SerializeField] private string winMessage = "SHIFT COMPLETE";
    [SerializeField] private string loseMessage = "SHIFT FAILED";


    //Artifacts that have been seen breached at any point this shift
    private readonly HashSet<ArtifactBase> everBreached = new HashSet<ArtifactBase>();


    private void Awake()
    {
        Instance = this;
        IsShowing = false;
        PlayerLost = false;

        BreachedCount = 0;
        TotalArtifacts = 0;

    }

    private void Start()
    {

        if(panel == null)
        {
            Debug.LogError("[EndOfShiftScreen] 'Panel' is not assigned.", this);
            return;
        }

        if(panel == gameObject)
        {
            Debug.LogError("[EndOfShiftScreen] This script is on the same object as panel. "
                + "Hiding the panel would switch the script off. Put it on a different object.", this);
        }

        panel.SetActive(false);

        if (clock == null) clock = FindFirstObjectByType<GameClock>();
        if(clock == null)
        {
            Debug.LogError("[EndOfShiftScreen] No GameClock Found. " +
                "Drag it into the 'Clock' field.", this);
            return;
        }

        clock.OnClockFinished += HandleClockFinished;

        //If clock has already finished before we started listening, open right away
        if (clock.IsFinished) HandleClockFinished();
    }


    private void Update()
    {
        if (IsShowing) return;

        //every player reads the artifacts' synced state, so this works for both host and clients
        TrackArtifacts();

        if(endShiftEarlyOnLoss && ArtifactManager.All_Artifacts.Count > 0 && 
            CountBreaches() >= Mathf.Max(1, breachesToLose))
        {
            ShowWithScore(null);
        }
    }

    private void onDestroy()
    {
        if (clock != null) clock.OnClockFinished -= HandleClockFinished;
        if (Instance == this) Instance = null;
        IsShowing = false;
    }

    private void HandleClockFinished()
    {
        ShowWithScore(FormatHour(clock.endHour));
    }



    //------------Artifact Tracking
    private void TrackArtifacts()
    {
        foreach (var art in ArtifactManager.All_Artifacts)
        {


            if(art != null && art.State.Value == ArtifactState.Breached)
            {

                everBreached.Add(art);
            }
        }
    }


    private bool IsBreached(ArtifactBase art)
    {

        if (art.State.Value == ArtifactState.Breached) return true;

        return countRecontainedAsBreached && everBreached.Contains(art);
    }


    private int CountBreaches()
    {


        int count = 0;
        foreach(var art in ArtifactManager.All_Artifacts)
        {
            if (art != null && IsBreached(art)) count++;
        }

        return count;
    }


    private string BuildSummary(int total, int breached)
    {

        var sb = new StringBuilder();

        sb.AppendLine($"Artifacts contained: {total - breached}/{total}");
        sb.AppendLine();

        foreach(var art in ArtifactManager.All_Artifacts)
        {

            if (art == null) continue;

            string artifactName = (art.Data != null && !string.IsNullOrEmpty(art.Data.ArtifactName))
                ? art.Data.ArtifactName
                : art.name;

            string status = IsBreached(art)
                ? "<color=#FF5555>BREACHED</color>"
                : "<color=#66DD66>CONTAINED</color>";

            sb.AppendLine($"{artifactName} - {status}");


        }

        return sb.ToString();
    }


    //Showing the screen
    private void ShowWithScore(string finalTime)
    {

        if (IsShowing || panel == null) return;

        TrackArtifacts();

        int total = ArtifactManager.All_Artifacts.Count;
        int breached = CountBreaches();


        TotalArtifacts = total;
        BreachedCount = breached;

        PlayerLost = breached >= Mathf.Max(1, breachesToLose);

        if (artifactSummaryText != null) artifactSummaryText.text = BuildSummary(total, breached);

        Show(finalTime, PlayerLost ? loseMessage : winMessage);
    }

    //Show the screen, safe to call more than once, only opens the fits time

    //pass null for finalTime to leave the time text as it is
    public void Show(string finalTime = "6:00 AM", string result = "")
    {
        if (IsShowing || panel == null) return;
        IsShowing = true;

        if (timeText != null && finalTime != null) timeText.text = finalTime;

        //only change the result line if a message was passed in, tect you types into resulttext in the editor is kept otherwise
        if (resultText != null && !string.IsNullOrEmpty(result)) resultText.text = result;

        panel.SetActive(true);


        //Mouse can be used by player to click buttons on screen
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }


    //change win/lose line
    public void SetResult(string message)
    {
        if (resultText != null) resultText.text = message;
    }

    //Hook main menu button on click, find scene pausemenu and use its loadMenu(), leaving works same as from pause menu

    //buttom and script inside same prefab, link will survive being saved as prefab

    public void ReturnToMainMenu()
    {

        var pause = FindFirstObjectByType<PauseMenu>();

        if(pause != null)
        {
            pause.LoadMenu();
        }

        else
        {
            Debug.LogError("[EndOfShiftScreen] No PauseMenu found in the scene, so it can't return to the main menu.", this);

        }
    }

    private static string FormatHour(int hour)
    {

        int hour24 = hour % 24;
        string suffix = hour24 < 12 ? "AM" : "PM";
        int hour12 = hour24 % 12;
        if (hour12 == 0) hour12 = 12;
        return $"{hour12}:00 {suffix}";
    }

}
