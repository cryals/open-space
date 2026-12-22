using Content.Shared.CartridgeLoader;

namespace Content.OpenSpace.Shared.CrewPoll;

/// <summary>
/// The previous poll ID prevents a delayed submission from replacing a newer result.
/// </summary>
[Serializable, NetSerializable]
public sealed class CrewPollCreateMessage(Guid previousId, string question, string[] options, int minutes)
    : CartridgeMessageEvent
{
    public const int MaxQuestionLength = 140;
    public const int MaxOptionLength = 60;
    public const int MinOptions = 2;
    public const int MaxOptions = 5;
    public const int ShortMinutes = 1;
    public const int DefaultMinutes = 3;
    public const int LongMinutes = 5;

    public readonly Guid PreviousId = previousId;
    public readonly string Question = question;
    public readonly string[] Options = options;
    public readonly int Minutes = minutes;

    /// <summary>
    /// Checks the same limits on both sides before accepting a ballot.
    /// </summary>
    public bool IsValid()
    {
        if (Minutes is not (ShortMinutes or DefaultMinutes or LongMinutes)
            || !ValidText(Question, MaxQuestionLength)
            || Options is not { Length: 0 or >= MinOptions and <= MaxOptions })
            return false;

        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var option in Options)
        {
            if (!ValidText(option, MaxOptionLength) || !unique.Add(option.Trim()))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Supplies localized answer keys for an empty answer list.
    /// </summary>
    public string[] GetEffectiveOptions()
    {
        if (Options.Length == 0)
            return ["crew-poll-for", "crew-poll-against", "crew-poll-abstain"];

        var options = new string[Options.Length];
        for (var index = 0; index < options.Length; index++)
            options[index] = Options[index].Trim();
        return options;
    }

    /// <summary>
    /// Accepts nonblank, single-line plain text within the specified length.
    /// </summary>
    public static bool ValidText(string text, int limit)
    {
        if (text == null || text.Length > limit || string.IsNullOrWhiteSpace(text))
            return false;

        foreach (var character in text)
        {
            if (char.IsControl(character) || character is '\u2028' or '\u2029')
                return false;
        }

        return true;
    }
}
