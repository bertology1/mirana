namespace GameAtlas.Core.Library;

/// <summary>
/// #372: the controller keyboard for a collection's name: digits and three rows of letters (10, 10, 9 and 7 keys).
/// Letters start as capitals at the start of each word. No UI here: the dialog draws it and passes the presses on.
/// </summary>
public sealed class NameKeyboard(string start = "", int max = GameCollections.MaxName)
{
    public static readonly IReadOnlyList<string> Rows = ["1234567890", "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM"];

    public string Text { get; private set; } = start.Length > max ? start[..max] : start;
    public int Row { get; private set; } = 1;
    public int Column { get; private set; }
    public int Max => max;
    public string Count => $"{Text.Length} of {max} characters";

    /// <summary>The next letter is a capital: at the start and after a space.</summary>
    public bool Capital => Text.Length == 0 || Text[^1] == ' ';

    /// <summary>◀▶▲▼ on the keys; false at an edge. Between rows of different lengths it goes to the nearest key.</summary>
    public bool Move(int dx, int dy)
    {
        var row = Math.Clamp(Row + dy, 0, Rows.Count - 1);
        var column = Column;
        if (row != Row)
        {
            // Rows are centred, so the key above or below is at the same distance from the middle.
            var centre = Column - (Rows[Row].Length - 1) / 2.0;
            column = (int)Math.Round(centre + (Rows[row].Length - 1) / 2.0, MidpointRounding.ToZero);
        }
        column = Math.Clamp(column + dx, 0, Rows[row].Length - 1);
        if (row == Row && column == Column) return false;
        (Row, Column) = (row, column);
        return true;
    }

    public void Focus(int row, int column)
    {
        Row = Math.Clamp(row, 0, Rows.Count - 1);
        Column = Math.Clamp(column, 0, Rows[Row].Length - 1);
    }

    /// <summary>A: types the focused key.</summary>
    public bool Press()
    {
        var key = Rows[Row][Column];
        return Type(Capital ? key : char.ToLowerInvariant(key));
    }

    /// <summary>A character from a real keyboard, or Y's space. No space first, or two in a row.</summary>
    public bool Type(char c)
    {
        if (char.IsControl(c) || Text.Length >= max || c == ' ' && Capital) return false;
        Text += c;
        return true;
    }

    /// <summary>X: takes the last character off.</summary>
    public bool Delete()
    {
        if (Text.Length == 0) return false;
        Text = Text[..^1];
        return true;
    }
}
