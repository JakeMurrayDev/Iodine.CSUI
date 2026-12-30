namespace Iodine.CSUI;

/// <summary>Specifies what a text field holds, which lets the system offer to fill it in and choose its keyboard.</summary>
public enum TextContent : byte
{
    /// <summary>Specifies nothing in particular.</summary>
    Unspecified,

    /// <summary>Specifies a person's whole name.</summary>
    Name,

    /// <summary>Specifies a title before a name, such as Dr.</summary>
    NamePrefix,

    /// <summary>Specifies a person's given name.</summary>
    GivenName,

    /// <summary>Specifies a person's middle name.</summary>
    MiddleName,

    /// <summary>Specifies a person's family name.</summary>
    FamilyName,

    /// <summary>Specifies what follows a name, such as Jr.</summary>
    NameSuffix,

    /// <summary>Specifies a nickname.</summary>
    Nickname,

    /// <summary>Specifies a job title.</summary>
    JobTitle,

    /// <summary>Specifies the name of an organization.</summary>
    Organization,

    /// <summary>Specifies an email address.</summary>
    Email,

    /// <summary>Specifies a telephone number.</summary>
    Phone,

    /// <summary>Specifies the address of a web page.</summary>
    Url,

    /// <summary>Specifies a whole street address.</summary>
    StreetAddress,

    /// <summary>Specifies the first line of a street address.</summary>
    AddressLine1,

    /// <summary>Specifies the second line of a street address.</summary>
    AddressLine2,

    /// <summary>Specifies a city.</summary>
    City,

    /// <summary>Specifies a state, a province or another part of a country.</summary>
    State,

    /// <summary>Specifies a postal code.</summary>
    PostalCode,

    /// <summary>Specifies a country.</summary>
    Country,

    /// <summary>Specifies the name a person signs in with.</summary>
    Username,

    /// <summary>Specifies the password of an account there is already.</summary>
    Password,

    /// <summary>Specifies the password of an account being made, or one that replaces another: the system offers a strong one.</summary>
    NewPassword,

    /// <summary>Specifies a code sent to the person to sign in with once.</summary>
    OneTimeCode,

    /// <summary>Specifies the number of a payment card.</summary>
    CardNumber,

    /// <summary>Specifies the name on a payment card.</summary>
    CardName,

    /// <summary>Specifies when a payment card expires.</summary>
    CardExpiration,

    /// <summary>Specifies the security code of a payment card.</summary>
    CardSecurityCode,

    /// <summary>Specifies a date of birth.</summary>
    Birthdate,
}

/// <summary>Specifies the on-screen keyboard a text field brings up.</summary>
public enum TextKeyboard : byte
{
    /// <summary>Specifies the keyboard that suits the field's <see cref="TextContent"/>, or else the person's own.</summary>
    Default,

    /// <summary>Specifies a keyboard for ASCII characters.</summary>
    Ascii,

    /// <summary>Specifies digits and punctuation.</summary>
    Punctuation,

    /// <summary>Specifies digits alone.</summary>
    Digits,

    /// <summary>Specifies digits and the decimal separator.</summary>
    Decimal,

    /// <summary>Specifies the keys of a telephone.</summary>
    Phone,

    /// <summary>Specifies a keyboard with @ and the full stop at hand.</summary>
    Email,

    /// <summary>Specifies a keyboard with the slash and the full stop at hand.</summary>
    Url,

    /// <summary>Specifies a keyboard for words to look up on the web or an address.</summary>
    WebSearch,
}

/// <summary>Specifies what the return key of an on-screen keyboard says it does.</summary>
public enum ReturnKey : byte
{
    /// <summary>Specifies the key's usual label.</summary>
    Default,

    /// <summary>Specifies that it opens what was typed.</summary>
    Go,

    /// <summary>Specifies that it goes to the next field, which it then does unless a handler takes Enter.</summary>
    Next,

    /// <summary>Specifies that it searches.</summary>
    Search,

    /// <summary>Specifies that it sends.</summary>
    Send,

    /// <summary>Specifies that typing is done.</summary>
    Done,

    /// <summary>Specifies that it goes on to the next step.</summary>
    Continue,

    /// <summary>Specifies that it joins, as a network or a room.</summary>
    Join,

    /// <summary>Specifies that it finds a way to a place.</summary>
    Route,
}

/// <summary>Specifies which letters an on-screen keyboard makes capital by itself.</summary>
public enum TextCapitalization : byte
{
    /// <summary>Specifies what suits the field's <see cref="TextContent"/>, or else the first letter of each sentence.</summary>
    Default,

    /// <summary>Specifies none.</summary>
    None,

    /// <summary>Specifies the first letter of each word.</summary>
    Words,

    /// <summary>Specifies the first letter of each sentence.</summary>
    Sentences,

    /// <summary>Specifies every letter.</summary>
    All,
}

/// <summary>Specifies whether the system corrects what is typed.</summary>
public enum TextCorrection : byte
{
    /// <summary>Specifies what suits the field's <see cref="TextContent"/>, or else the person's own setting.</summary>
    Default,

    /// <summary>Specifies that words are corrected.</summary>
    On,

    /// <summary>Specifies that they are left alone, as a name or a code should be.</summary>
    Off,
}

/// <summary>Represents what a system with an on-screen keyboard should know of a text field to help with typing in it.</summary>
/// <remarks>
/// Saying what the field holds is usually enough: <see cref="TextContent.Email"/> also brings up the keyboard with the @, and
/// turns capitals and corrections off. The other values override what follows from it.
/// </remarks>
/// <param name="Content">What the field holds.</param>
/// <param name="Keyboard">The keyboard it brings up.</param>
/// <param name="ReturnKey">What the return key says.</param>
/// <param name="Capitalization">Which letters become capital by themselves.</param>
/// <param name="Correction">Whether what is typed is corrected.</param>
public readonly record struct TextTraits(TextContent Content = TextContent.Unspecified, TextKeyboard Keyboard = TextKeyboard.Default,
    ReturnKey ReturnKey = ReturnKey.Default, TextCapitalization Capitalization = TextCapitalization.Default, TextCorrection Correction = TextCorrection.Default)
{
    /// <summary>The same with nothing left to what the field holds: only <see cref="ReturnKey.Default"/> and <see cref="TextCorrection.Default"/> can remain.</summary>
    internal TextTraits Resolved(bool secret)
    {
        var keyboard = Keyboard != TextKeyboard.Default ? Keyboard : Content switch
        {
            TextContent.Email => TextKeyboard.Email,
            TextContent.Phone => TextKeyboard.Phone,
            TextContent.Url => TextKeyboard.Url,
            TextContent.OneTimeCode or TextContent.CardNumber or TextContent.CardSecurityCode => TextKeyboard.Digits,
            TextContent.CardExpiration or TextContent.PostalCode => TextKeyboard.Punctuation,
            _ => TextKeyboard.Default,
        };
        bool code = secret || Content is TextContent.Email or TextContent.Phone or TextContent.Url or TextContent.Username or TextContent.Password
            or TextContent.NewPassword or TextContent.OneTimeCode or TextContent.CardNumber or TextContent.CardExpiration or TextContent.CardSecurityCode;
        bool name = Content is >= TextContent.Name and <= TextContent.Organization or >= TextContent.StreetAddress and <= TextContent.State
            or TextContent.Country or TextContent.CardName;
        var capitals = Capitalization != TextCapitalization.Default ? Capitalization
            : code ? TextCapitalization.None
            : name ? TextCapitalization.Words
            : Content == TextContent.PostalCode ? TextCapitalization.All
            : TextCapitalization.Sentences;
        var correction = Correction != TextCorrection.Default || !(code || name || Content == TextContent.PostalCode) ? Correction : TextCorrection.Off;
        return this with { Keyboard = keyboard, Capitalization = capitals, Correction = correction };
    }
}
