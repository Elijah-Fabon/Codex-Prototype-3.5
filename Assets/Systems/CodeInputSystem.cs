using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

[Serializable]
public class InputCode
{
    public string name;
    public bool anywhere;          // true = works at all times
    public CodeButton[] sequence;
    public UnityEvent onMatched;
}

public class CodeInputSystem : MonoBehaviour
{
    [SerializeField] InputTrackerSystem input;
    [SerializeField] List<InputCode> codes;
    [SerializeField] float timeout = 1.5f; // max gap between presses before the sequence resets

    // Fired for every code that is entered, with its name. Anything can listen without being wired
    // up in the inspector (enemies, doors...). The inspector's onMatched still works as well.
    public static event Action<string> CodeMatched;

    readonly List<CodeButton> buffer = new();
    float lastPressTime;
    int maxLength;

    int zoneCount; // how many code spots the player is currently inside

    // The own codes of the zones the player is standing in right now
    readonly List<List<InputCode>> zoneCodeLists = new();

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    void OnEnable()
    {
        RecalculateMaxLength();
        input.CodeButtonPressed += OnPressed;
    }

    void OnDisable() => input.CodeButtonPressed -= OnPressed;

    void OnPressed(CodeButton button)
    {
        if (Time.unscaledTime - lastPressTime > timeout) buffer.Clear();
        lastPressTime = Time.unscaledTime;

        buffer.Add(button);
        if (buffer.Count > maxLength) buffer.RemoveAt(0);

        // A zone's own codes come first, then the player's list. (A copy, since a code can move
        // the player out of a zone while it runs.)
        foreach (var zoneCodes in zoneCodeLists.ToArray())
            if (TryMatch(zoneCodes, true)) return;

        TryMatch(codes, false);
    }

    bool TryMatch(List<InputCode> list, bool isZoneList)
    {
        foreach (var code in list)
        {
            // The player's own codes work anywhere, or inside any code zone if "anywhere" is off
            if (!isZoneList && !code.anywhere && zoneCount <= 0) continue;
            if (!EndsWith(code.sequence)) continue;

            Debug.Log($"Code entered: {code.name}");
            code.onMatched?.Invoke();
            CodeMatched?.Invoke(code.name);
            buffer.Clear();
            return true;
        }

        return false;
    }

    // The buffer only keeps as many presses as the longest code that can currently match
    void RecalculateMaxLength()
    {
        maxLength = 0;
        foreach (var c in codes) maxLength = Mathf.Max(maxLength, c.sequence.Length);

        foreach (var list in zoneCodeLists)
            foreach (var c in list) maxLength = Mathf.Max(maxLength, c.sequence.Length);
    }

    bool EndsWith(CodeButton[] sequence)
    {
        if (sequence.Length == 0 || buffer.Count < sequence.Length) return false;

        int offset = buffer.Count - sequence.Length;
        for (int i = 0; i < sequence.Length; i++)
            if (buffer[offset + i] != sequence[i]) return false;

        return true;
    }

    // A zone calls these as the player walks in and out, with its own codes (if it has any)
    public void EnterZone(List<InputCode> zoneCodes = null)
    {
        zoneCount++;

        if (zoneCodes != null && zoneCodes.Count > 0)
        {
            zoneCodeLists.Add(zoneCodes);
            RecalculateMaxLength();
        }
    }

    public void ExitZone(List<InputCode> zoneCodes = null)
    {
        zoneCount = Mathf.Max(0, zoneCount - 1);

        if (zoneCodes != null && zoneCodeLists.Remove(zoneCodes))
            RecalculateMaxLength();
    }
}
