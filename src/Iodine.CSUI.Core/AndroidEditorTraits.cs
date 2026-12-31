namespace Iodine.CSUI;

/// <summary>What Android's keyboards are told of a field, as the numbers Android has for it (<c>InputType</c> and <c>EditorInfo</c>).</summary>
internal static class AndroidEditorTraits
{
    const int Words = 1, Number = 2, Phone = 3, Date = 4 | 0x10;
    const int Uri = 0x10, EmailAddress = 0x20, PersonName = 0x60, PostalAddress = 0x70, Password = 0x80, VisiblePassword = 0x90;
    const int CapitalLetters = 0x1000, CapitalWords = 0x2000, CapitalSentences = 0x4000, Corrects = 0x8000, Lines = 0x20000, NoSuggestions = 0x80000;
    const int Decimal = 0x2000, NumberPassword = 0x10;
    const int None = 1, Go = 2, Search = 3, Send = 4, Next = 5, Done = 6;
    const int LearnsNothing = 0x1000000, NotFullScreen = 0x2000000, EnterIsEnter = 0x40000000, Ascii = unchecked((int)0x80000000);

    /// <summary>What kind of text it is, which chooses the keyboard (<c>EditorInfo.inputType</c>).</summary>
    public static int InputType(in TextSession session)
    {
        if (session.Kind == TextClientKind.Keys)
        {
            return Words | VisiblePassword | NoSuggestions;
        }

        var traits = session.Traits;
        switch (traits.Keyboard)
        {
            case TextKeyboard.Digits or TextKeyboard.Decimal:
                return Number | (traits.Keyboard == TextKeyboard.Decimal ? Decimal : 0) | (session.Secret ? NumberPassword : 0);
            case TextKeyboard.Phone when !session.Secret:
                return Phone;
            case TextKeyboard.Punctuation when traits.Content == TextContent.CardExpiration && !session.Secret:
                return Date;
        }

        if (session.Secret)
        {
            return Words | Password;
        }

        int type = Words | (session.Multiline ? Lines : 0) | traits.Capitalization switch
        {
            TextCapitalization.All => CapitalLetters,
            TextCapitalization.Words => CapitalWords,
            TextCapitalization.Sentences => CapitalSentences,
            _ => 0,
        };
        bool named = traits.Content is >= TextContent.Name and <= TextContent.Organization or >= TextContent.StreetAddress and <= TextContent.State
            or TextContent.Country or TextContent.CardName;
        type |= traits.Correction != TextCorrection.Off ? Corrects : named && !session.Multiline ? 0 : NoSuggestions;
        return type | traits.Keyboard switch
        {
            TextKeyboard.Email => EmailAddress,
            TextKeyboard.Url or TextKeyboard.WebSearch => Uri,
            _ => traits.Content switch
            {
                TextContent.Password or TextContent.NewPassword => VisiblePassword,
                TextContent.StreetAddress or TextContent.AddressLine1 or TextContent.AddressLine2 => PostalAddress,
                >= TextContent.Name and <= TextContent.Nickname or TextContent.CardName => PersonName,
                _ => 0,
            },
        };
    }

    /// <summary>
    /// What the return key does, which the keyboard shows in the person's language, and what the keyboard is not to do
    /// (<c>EditorInfo.imeOptions</c>): fill the screen of a phone held sideways, or learn from a password, a code or a card.
    /// </summary>
    public static int Options(in TextSession session)
    {
        var traits = session.Traits;
        bool lines = session.Kind == TextClientKind.Keys || session.Multiline && traits.ReturnKey == ReturnKey.Default;
        bool learns = session.Kind != TextClientKind.Keys && !session.Secret
            && traits.Content is not (TextContent.Password or TextContent.NewPassword or >= TextContent.OneTimeCode and <= TextContent.CardSecurityCode);
        return NotFullScreen | (learns ? 0 : LearnsNothing) | (traits.Keyboard == TextKeyboard.Ascii ? Ascii : 0) | (lines ? None | EnterIsEnter : traits.ReturnKey switch
        {
            ReturnKey.Go or ReturnKey.Join or ReturnKey.Route => Go,
            ReturnKey.Next or ReturnKey.Continue => Next,
            ReturnKey.Search => Search,
            ReturnKey.Send => Send,
            _ => Done,
        });
    }
}
