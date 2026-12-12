using static Iodine.CSUI.Typography.BidiClass;

namespace Iodine.CSUI.Typography;


/// <summary>
/// The Unicode Bidirectional Algorithm (UAX #9, Unicode 17) through rule L2: explicit embeddings, overrides
/// and isolates, weak and neutral types, paired brackets, implicit levels, and line reordering. Conformance
/// is checked against the full BidiCharacterTest.txt.
/// <para>
/// One resolver is reused for every paragraph, so its working arrays grow to the longest paragraph and then
/// stop allocating. It works per code point; levels come back per UTF-16 unit (both units of a surrogate pair
/// get the code point's level). Belongs to one thread.
/// </para>
/// </summary>
internal sealed class BidiResolver
{
    const int MaxDepth = 125;

    // Per code point.
    int[] _cps = new int[64];
    int[] _unit = new int[64];          // UTF-16 index of the code point
    BidiClass[] _initial = new BidiClass[64];
    BidiClass[] _types = new BidiClass[64];
    byte[] _levels = new byte[64];      // embedding levels from X1-X8
    byte[] _resolved = new byte[64];    // final levels, from I1-I2 (kept apart: sos and eos read embedding levels)
    int[] _matchPdi = new int[64];      // an isolate initiator's matching PDI, or n
    int[] _matchInit = new int[64];     // a PDI's matching isolate initiator, or -1
    int[] _runOf = new int[64];         // level run of a kept code point
    int[] _keep = new int[64];          // code points not removed by X9, in order
    int[] _runStart = new int[65];      // level runs, as ranges of _keep
    int[] _seq = new int[64];           // the isolating run sequence being resolved
    BidiClass[] _st = new BidiClass[64];   // its types
    int _n;

    // X1-X8 directional status stack.
    readonly byte[] _stackLevel = new byte[MaxDepth + 2];
    readonly BidiClass[] _stackOverride = new BidiClass[MaxDepth + 2];
    readonly bool[] _stackIsolate = new bool[MaxDepth + 2];

    // N0 bracket pairs: openings pending, then the pairs found, sorted by opening position.
    const int MaxBrackets = 63;
    readonly int[] _openPos = new int[MaxBrackets];
    readonly int[] _openPair = new int[MaxBrackets];
    int[] _pairOpen = new int[16];
    int[] _pairClose = new int[16];

    /// <summary>
    /// Resolve one paragraph's embedding levels (through rule I2) into <paramref name="levels"/>, one per UTF-16
    /// unit, and return the paragraph level. A paragraph separator, if any, should be its last character.
    /// Lines then take <see cref="ApplyLineRules"/> and <see cref="Reorder"/>.
    /// </summary>
    public byte Resolve(ReadOnlySpan<char> text, TextDirection direction, Span<byte> levels)
    {
        if (levels.Length < text.Length)
        {
            throw new ArgumentException("Iodine: One level per UTF-16 unit is needed.", nameof(levels));
        }

        Load(text);
        int n = _n;
        FindIsolatePairs();
        byte paragraph = direction switch
        {
            TextDirection.LeftToRight => 0,
            TextDirection.RightToLeft => 1,
            _ => FirstStrong(0, n) == 1 ? (byte)1 : (byte)0,
        };
        if (n == 0)
        {
            return paragraph;
        }

        Explicit(paragraph);
        BuildLevelRuns();
        ResolveSequences(paragraph);
        // X9's removed characters take the level of the character before them.
        for (int i = 0; i < n; i++)
        {
            if (IsRemoved(_initial[i]))
            {
                _resolved[i] = i == 0 ? paragraph : _resolved[i - 1];
            }
        }

        for (int i = 0; i < n; i++)
        {
            int end = i + 1 < n ? _unit[i + 1] : text.Length;
            levels[_unit[i]..end].Fill(_resolved[i]);
        }
        return paragraph;
    }

    /// <summary>Whether <paramref name="text"/> has anything that could make a level odd (any R, AL, AN or explicit RTL formatting).</summary>
    public static bool NeedsResolving(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c < 0x0590)
            {
                continue;   // below Hebrew everything is L, weak or neutral
            }

            int cp = UnicodeData.CodePointAt(text, i, out int len);
            if (len == 2)
            {
                i++;
            }

            if (UnicodeData.Bidi(cp) is R or AL or AN or RLE or RLO or RLI or FSI)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Rule L1 for one line: segment and paragraph separators, and whitespace (with isolate and removed
    /// formatting characters) before them or at the end of the line, return to the paragraph level.
    /// </summary>
    public static void ApplyLineRules(ReadOnlySpan<char> line, Span<byte> levels, byte paragraph)
    {
        int whitespace = -1;   // start of the whitespace run that reaches here, if any
        for (int i = 0; i < line.Length;)
        {
            int cp = UnicodeData.CodePointAt(line, i, out int len);
            var t = UnicodeData.Bidi(cp);
            if (t is S or B)
            {
                levels[(whitespace >= 0 ? whitespace : i)..(i + len)].Fill(paragraph);
                whitespace = -1;
            }
            else if (IsWhitespaceForL1(t))
            {
                if (whitespace < 0)
                {
                    whitespace = i;
                }
            }
            else
            {
                whitespace = -1;
            }

            i += len;
        }
        if (whitespace >= 0)
        {
            levels[whitespace..line.Length].Fill(paragraph);
        }
    }

    /// <summary>
    /// Rule L2: the visual order of items (characters or runs) with the given levels. <paramref name="order"/>
    /// receives, for each visual position from the left, the logical index of the item shown there.
    /// </summary>
    public static void Reorder(ReadOnlySpan<byte> levels, Span<int> order)
    {
        int n = levels.Length;
        byte max = 0, minOdd = byte.MaxValue;
        for (int i = 0; i < n; i++)
        {
            order[i] = i;
            byte l = levels[i];
            if (l > max)
            {
                max = l;
            }

            if ((l & 1) == 1 && l < minOdd)
            {
                minOdd = l;
            }
        }
        for (int level = max; level >= minOdd && level > 0; level--)
        {
            for (int i = 0; i < n;)
            {
                if (levels[order[i]] < level) { i++; continue; }
                // order[i..] holds items in the current arrangement; reverse the run whose levels are >= level.
                int end = i;
                while (end < n && levels[order[end]] >= level)
                {
                    end++;
                }

                order[i..end].Reverse();
                i = end;
            }
        }
    }

    // ---------------------------------------------------------------- setup

    void Load(ReadOnlySpan<char> text)
    {
        if (_cps.Length < text.Length)
        {
            Grow(text.Length);
        }

        int n = 0;
        for (int i = 0; i < text.Length;)
        {
            int cp = UnicodeData.CodePointAt(text, i, out int len);
            _cps[n] = cp;
            _unit[n] = i;
            _initial[n] = _types[n] = UnicodeData.Bidi(cp);
            n++;
            i += len;
        }
        _n = n;
    }

    void Grow(int length)
    {
        int size = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)length);
        _cps = new int[size];
        _unit = new int[size];
        _initial = new BidiClass[size];
        _types = new BidiClass[size];
        _levels = new byte[size];
        _resolved = new byte[size];
        _matchPdi = new int[size];
        _matchInit = new int[size];
        _runOf = new int[size];
        _keep = new int[size];
        _runStart = new int[size + 1];
        _seq = new int[size];
        _st = new BidiClass[size];
    }

    static bool IsIsolateInitiator(BidiClass t) => t is LRI or RLI or FSI;
    static bool IsRemoved(BidiClass t) => t is RLE or LRE or RLO or LRO or PDF or BN;
    static bool IsNeutralOrIsolate(BidiClass t) => t is B or S or WS or ON or LRI or RLI or FSI or PDI;
    static bool IsWhitespaceForL1(BidiClass t) => t is WS or FSI or LRI or RLI or PDI || IsRemoved(t);

    /// <summary>BD9: match isolate initiators with PDIs.</summary>
    void FindIsolatePairs()
    {
        int n = _n;
        int depth = 0;   // open initiators, kept on _seq as a stack
        for (int i = 0; i < n; i++)
        {
            _matchPdi[i] = n;
            _matchInit[i] = -1;
            var t = _initial[i];
            if (IsIsolateInitiator(t))
            {
                _seq[depth++] = i;
            }
            else if (t == PDI && depth > 0)
            {
                int open = _seq[--depth];
                _matchPdi[open] = i;
                _matchInit[i] = open;
            }
            else if (t == B)
            {
                depth = 0;
            }
        }
    }

    /// <summary>P2, P3: 0 or 1 for the first strong character in [from, to), skipping isolates; -1 if none.</summary>
    int FirstStrong(int from, int to)
    {
        for (int i = from; i < to; i++)
        {
            var t = _initial[i];
            if (t == L)
            {
                return 0;
            }

            if (t is R or AL)
            {
                return 1;
            }

            if (IsIsolateInitiator(t))
            {
                i = _matchPdi[i];
            }
        }
        return -1;
    }

    // ---------------------------------------------------------------- X1-X8

    void Explicit(byte paragraph)
    {
        int n = _n;
        int depth = 0;
        void Push(byte level, BidiClass over, bool isolate)
        {
            _stackLevel[depth] = level;
            _stackOverride[depth] = over;
            _stackIsolate[depth] = isolate;
            depth++;
        }
        Push(paragraph, ON, false);
        int overflowIsolates = 0, overflowEmbeddings = 0, validIsolates = 0;
        for (int i = 0; i < n; i++)
        {
            var t = _initial[i];
            byte top = _stackLevel[depth - 1];
            var over = _stackOverride[depth - 1];
            switch (t)
            {
                case RLE or LRE or RLO or LRO or RLI or LRI or FSI:
                    {
                        bool isolate = IsIsolateInitiator(t);
                        bool rtl = t is RLE or RLO or RLI || (t == FSI && FirstStrong(i + 1, _matchPdi[i]) == 1);
                        if (isolate)
                        {
                            _levels[i] = top;
                            if (over != ON)
                            {
                                _types[i] = over;
                            }
                        }
                        byte level = rtl ? (byte)((top + 1) | 1) : (byte)((top + 2) & ~1);
                        if (level <= MaxDepth && overflowIsolates == 0 && overflowEmbeddings == 0)
                        {
                            if (isolate)
                            {
                                validIsolates++;
                            }

                            Push(level, t == LRO ? L : t == RLO ? R : ON, isolate);
                            if (!isolate)
                            {
                                _levels[i] = level;
                            }
                        }
                        else if (isolate)
                        {
                            overflowIsolates++;
                        }
                        else
                        {
                            if (overflowIsolates == 0)
                            {
                                overflowEmbeddings++;
                            }

                            _levels[i] = top;
                        }
                        break;
                    }
                case PDI:
                    if (overflowIsolates > 0)
                    {
                        overflowIsolates--;
                    }
                    else if (validIsolates > 0)
                    {
                        overflowEmbeddings = 0;
                        while (!_stackIsolate[depth - 1])
                        {
                            depth--;
                        }

                        depth--;
                        validIsolates--;
                    }
                    _levels[i] = _stackLevel[depth - 1];
                    if (_stackOverride[depth - 1] != ON)
                    {
                        _types[i] = _stackOverride[depth - 1];
                    }

                    break;
                case PDF:
                    _levels[i] = top;
                    if (overflowIsolates > 0) { }
                    else if (overflowEmbeddings > 0)
                    {
                        overflowEmbeddings--;
                    }
                    else if (!_stackIsolate[depth - 1] && depth >= 2)
                    {
                        depth--;
                    }

                    break;
                case B:
                    _levels[i] = paragraph;
                    break;
                default:
                    _levels[i] = top;
                    if (over != ON)
                    {
                        _types[i] = over;
                    }

                    break;
            }
        }
    }

    // ---------------------------------------------------------------- X9, X10

    int _keepCount, _runCount;

    void BuildLevelRuns()
    {
        int n = _n, m = 0, runs = 0;
        for (int i = 0; i < n; i++)
        {
            if (IsRemoved(_initial[i]))
            {
                continue;
            }

            if (m == 0 || _levels[i] != _levels[_keep[m - 1]])
            {
                _runStart[runs++] = m;
            }

            _runOf[i] = runs - 1;
            _keep[m++] = i;
        }
        _runStart[runs] = m;
        _keepCount = m;
        _runCount = runs;
    }

    void ResolveSequences(byte paragraph)
    {
        for (int run = 0; run < _runCount; run++)
        {
            int first = _keep[_runStart[run]];
            if (_initial[first] == PDI && _matchInit[first] >= 0)
            {
                continue;   // continues an earlier sequence
            }

            int len = 0;
            int r = run;
            while (true)
            {
                for (int k = _runStart[r]; k < _runStart[r + 1]; k++)
                {
                    _seq[len++] = _keep[k];
                }

                int last = _seq[len - 1];
                if (!IsIsolateInitiator(_initial[last]) || _matchPdi[last] >= _n)
                {
                    break;
                }

                r = _runOf[_matchPdi[last]];
            }
            ResolveSequence(len, paragraph);
        }
    }

    // ---------------------------------------------------------------- W1-I2

    void ResolveSequence(int len, byte paragraph)
    {
        var seq = _seq;
        var st = _st;
        int start = seq[0], end = seq[len - 1];
        byte level = _levels[start];

        int prev = start - 1;
        while (prev >= 0 && IsRemoved(_initial[prev]))
        {
            prev--;
        }

        byte prevLevel = prev >= 0 ? _levels[prev] : paragraph;
        var sos = (Math.Max(prevLevel, level) & 1) == 0 ? L : R;
        byte nextLevel;
        if (IsIsolateInitiator(_initial[end]))
        {
            nextLevel = paragraph;
        }
        else
        {
            int next = end + 1;
            while (next < _n && IsRemoved(_initial[next]))
            {
                next++;
            }

            nextLevel = next < _n ? _levels[next] : paragraph;
        }
        var eos = (Math.Max(nextLevel, level) & 1) == 0 ? L : R;
        var embedding = (level & 1) == 0 ? L : R;

        for (int j = 0; j < len; j++)
        {
            st[j] = _types[seq[j]];
        }

        // W1: non-spacing marks take the type before them.
        for (int j = 0; j < len; j++)
        {
            if (st[j] == NSM)
            {
                st[j] = j == 0 ? sos : st[j - 1] is LRI or RLI or FSI or PDI ? ON : st[j - 1];
            }
        }
        // W2: European numbers after Arabic letters are Arabic numbers. W3: AL is R.
        var strong = sos;
        for (int j = 0; j < len; j++)
        {
            var t = st[j];
            if (t is L or R or AL)
            {
                strong = t;
            }
            else if (t == EN && strong == AL)
            {
                st[j] = AN;
            }
        }
        for (int j = 0; j < len; j++)
        {
            if (st[j] == AL)
            {
                st[j] = R;
            }
        }
        // W4: a single separator between two numbers of the same kind joins them.
        for (int j = 1; j < len - 1; j++)
        {
            var t = st[j];
            if (t == ES && st[j - 1] == EN && st[j + 1] == EN)
            {
                st[j] = EN;
            }
            else if (t == CS && st[j - 1] == EN && st[j + 1] == EN)
            {
                st[j] = EN;
            }
            else if (t == CS && st[j - 1] == AN && st[j + 1] == AN)
            {
                st[j] = AN;
            }
        }
        // W5: terminators next to European numbers join them.
        for (int j = 0; j < len;)
        {
            if (st[j] != ET) { j++; continue; }
            int k = j;
            while (k < len && st[k] == ET)
            {
                k++;
            }

            if ((j > 0 && st[j - 1] == EN) || (k < len && st[k] == EN))
            {
                st.AsSpan(j, k - j).Fill(EN);
            }

            j = k;
        }
        // W6: remaining separators and terminators are neutral. W7: European numbers after L are L.
        for (int j = 0; j < len; j++)
        {
            if (st[j] is ES or ET or CS)
            {
                st[j] = ON;
            }
        }

        strong = sos;
        for (int j = 0; j < len; j++)
        {
            var t = st[j];
            if (t is L or R)
            {
                strong = t;
            }
            else if (t == EN && strong == L)
            {
                st[j] = L;
            }
        }

        ResolveBrackets(len, sos, embedding);

        // N1, N2: neutrals between two of the same direction take it; others take the embedding direction.
        for (int j = 0; j < len;)
        {
            if (!IsNeutralOrIsolate(st[j])) { j++; continue; }
            int k = j;
            while (k < len && IsNeutralOrIsolate(st[k]))
            {
                k++;
            }

            var before = j == 0 ? sos : st[j - 1] == L ? L : R;
            var after = k == len ? eos : st[k] == L ? L : R;
            st.AsSpan(j, k - j).Fill(before == after ? before : embedding);
            j = k;
        }

        // I1, I2.
        for (int j = 0; j < len; j++)
        {
            var t = st[j];
            int l = level;
            if ((l & 1) == 0)
            {
                if (t == R)
                {
                    l += 1;
                }
                else if (t is AN or EN)
                {
                    l += 2;
                }
            }
            else if (t is L or EN or AN)
            {
                l += 1;
            }

            _resolved[seq[j]] = (byte)l;
        }
    }

    /// <summary>BD16 and N0: paired brackets take the direction of what they enclose, or of their context.</summary>
    void ResolveBrackets(int len, BidiClass sos, BidiClass embedding)
    {
        var seq = _seq;
        var st = _st;
        int open = 0, pairs = 0;
        for (int j = 0; j < len; j++)
        {
            if (st[j] != ON || !UnicodeData.Bracket(_cps[seq[j]], out int pair, out bool opening))
            {
                continue;
            }

            if (opening)
            {
                if (open == MaxBrackets)
                {
                    break;   // BD16: stop at stack overflow
                }

                _openPos[open] = j;
                _openPair[open] = Canonical(pair);
                open++;
                continue;
            }
            int cp = Canonical(_cps[seq[j]]);
            for (int k = open - 1; k >= 0; k--)
            {
                if (_openPair[k] != cp)
                {
                    continue;
                }

                AddPair(ref pairs, _openPos[k], j);
                open = k;
                break;
            }
        }

        for (int p = 0; p < pairs; p++)
        {
            int o = _pairOpen[p], c = _pairClose[p];
            var found = ON;
            for (int k = o + 1; k < c; k++)
            {
                var d = StrongOf(st[k]);
                if (d == ON)
                {
                    continue;
                }

                found = d;
                if (d == embedding)
                {
                    break;
                }
            }
            if (found == ON)
            {
                continue;   // N0 d: nothing strong inside
            }

            var set = embedding;
            if (found != embedding)
            {
                var context = sos;
                for (int k = o - 1; k >= 0; k--)
                {
                    var d = StrongOf(st[k]);
                    if (d != ON) { context = d; break; }
                }
                if (context != embedding)
                {
                    set = context;
                }
            }
            SetBracket(o, set, len);
            SetBracket(c, set, len);
        }
    }

    void SetBracket(int j, BidiClass type, int len)
    {
        _st[j] = type;
        // Marks that followed the bracket before W1 follow it again.
        for (int k = j + 1; k < len && _types[_seq[k]] == NSM; k++)
        {
            _st[k] = type;
        }
    }

    static BidiClass StrongOf(BidiClass t) => t == L ? L : t is R or AL or EN or AN ? R : ON;

    /// <summary>U+2329 and U+232A are canonically U+3008 and U+3009, and pair with them.</summary>
    static int Canonical(int cp) => cp switch { 0x2329 => 0x3008, 0x232A => 0x3009, _ => cp };

    void AddPair(ref int pairs, int open, int close)
    {
        if (pairs == _pairOpen.Length)
        {
            Array.Resize(ref _pairOpen, pairs * 2);
            Array.Resize(ref _pairClose, pairs * 2);
        }
        // Keep the list sorted by opening position.
        int at = pairs;
        while (at > 0 && _pairOpen[at - 1] > open)
        {
            _pairOpen[at] = _pairOpen[at - 1];
            _pairClose[at] = _pairClose[at - 1];
            at--;
        }
        _pairOpen[at] = open;
        _pairClose[at] = close;
        pairs++;
    }
}
