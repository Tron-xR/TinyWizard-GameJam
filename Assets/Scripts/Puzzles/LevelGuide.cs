using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Splits a level that runs along +Z into sections. The last checkpoint the player has
/// walked past decides which hint is shown and where a fall puts them back.
/// </summary>
public class LevelGuide : MonoBehaviour
{
    [System.Serializable]
    public class Section
    {
        public Transform checkpoint;
        [TextArea] public string hint;
    }

    [SerializeField] private PlayerController player;
    [SerializeField] private Text hintText;
    [Tooltip("Ordered by Z.")]
    [SerializeField] private Section[] sections;
    [Tooltip("World height below which the player and props are put back.")]
    [SerializeField] private float fallHeight = -5f;
    [SerializeField] private PickupObject[] props;

    private Vector3[] propStarts;

    public int CurrentSection { get; private set; }

    private void Awake()
    {
        propStarts = new Vector3[props.Length];
        for (int i = 0; i < props.Length; i++) propStarts[i] = props[i].transform.position;
    }

    private void Start() => ShowHint();

    private void Update()
    {
        int section = 0;
        for (int i = 1; i < sections.Length; i++)
        {
            if (player.transform.position.z >= sections[i].checkpoint.position.z) section = i;
        }

        if (section != CurrentSection)
        {
            CurrentSection = section;
            ShowHint();
        }

        if (player.transform.position.y < fallHeight)
            player.Teleport(sections[CurrentSection].checkpoint.position);

        for (int i = 0; i < props.Length; i++)
        {
            if (props[i].IsHeld || props[i].transform.position.y >= fallHeight) continue;
            Rigidbody body = props[i].GetComponent<Rigidbody>();
            body.linearVelocity = Vector3.zero;
            body.position = propStarts[i];
            props[i].transform.position = propStarts[i];
        }
    }

    private void ShowHint()
    {
        if (hintText != null) hintText.text = sections[CurrentSection].hint;
    }
}
