namespace Iodine.CSUI;

/// <summary>
/// A binding's key context, compiled once when bound: names and values as interned numbers, in a flat array, so
/// matching a key press compares integers and allocates nothing.
/// <para>The focus path is a list of levels, one per node with a key context, innermost first. Each level is that
/// node's names and key=value pairs. <c>Editor</c>, <c>mode == insert</c>, <c>mode != insert</c>, <c>!</c>, <c>&amp;&amp;</c>
/// and <c>||</c> test one level; <c>A &gt; B</c> holds at a level where B does and A does at some level above it.
/// Tightest first: <c>!</c>, then <c>&amp;&amp;</c>, then <c>&gt;</c>, then <c>||</c>; parentheses group.</para>
/// </summary>
internal sealed class KeyContextExpr
{
    enum Op : byte { Name, Equal, NotEqual, Not, And, Or, Within }

    /// <summary>
    /// One term. For <c>Name</c>, A is the name; for <c>Equal</c> and <c>NotEqual</c>, A is the key and B the value;
    /// for <c>Not</c>, A is the operand; for <c>And</c> and <c>Or</c>, A and B are the operands; for <c>Within</c>
    /// (A &gt; B), A is the outer term and B the inner.
    /// </summary>
    readonly record struct Term(Op Op, int A, int B);

    readonly Term[] _terms;
    readonly int _root;

    /// <summary>The expression as written.</summary>
    public string Source { get; }

    KeyContextExpr(string source, Term[] terms, int root) => (Source, _terms, _root) = (source, terms, root);

    /// <summary>Compile <paramref name="text"/>; throws <see cref="FormatException"/> saying where it went wrong.</summary>
    public static KeyContextExpr Parse(string text)
    {
        var p = new Parser(text);
        int root = p.Or();
        p.SkipSpace();
        if (p.Pos < text.Length)
        {
            throw p.Error($"unexpected '{text[p.Pos]}'");
        }

        return new KeyContextExpr(text, p.Terms.ToArray(), root);
    }

    /// <summary>Whether the expression holds at <paramref name="level"/> of the focus path (0 is innermost).</summary>
    public bool MatchesAt(List<(NodeActions Actions, int Depth)> path, int level) => Eval(_root, path, level);

    bool Eval(int t, List<(NodeActions Actions, int Depth)> path, int level)
    {
        var term = _terms[t];
        switch (term.Op)
        {
            case Op.Name: return path[level].Actions.HasName(term.A);
            case Op.Equal: return path[level].Actions.ValueOf(term.A) == term.B;
            case Op.NotEqual: return path[level].Actions.ValueOf(term.A) != term.B;
            case Op.Not: return !Eval(term.A, path, level);
            case Op.And: return Eval(term.A, path, level) && Eval(term.B, path, level);
            case Op.Or: return Eval(term.A, path, level) || Eval(term.B, path, level);
            default:
                if (!Eval(term.B, path, level))
                {
                    return false;
                }

                for (int outer = level + 1; outer < path.Count; outer++)
                {
                    if (Eval(term.A, path, outer))
                    {
                        return true;
                    }
                }

                return false;
        }
    }

    sealed class Parser(string text)
    {
        public readonly List<Term> Terms = new();
        public int Pos;

        int Add(Op op, int a, int b = 0) { Terms.Add(new Term(op, a, b)); return Terms.Count - 1; }

        public FormatException Error(string what) =>
            new($"Key context '{text}': {what} at {Pos + 1}.");

        public void SkipSpace()
        {
            while (Pos < text.Length && char.IsWhiteSpace(text[Pos]))
            {
                Pos++;
            }
        }

        bool Take(string op)
        {
            SkipSpace();
            if (string.CompareOrdinal(text, Pos, op, 0, op.Length) != 0)
            {
                return false;
            }
            if (op == "!" && Pos + 1 < text.Length && text[Pos + 1] == '=')
            {
                return false;
            }

            Pos += op.Length;
            return true;
        }

        public int Or()
        {
            int left = Within();
            while (Take("||"))
            {
                left = Add(Op.Or, left, Within());
            }

            return left;
        }

        int Within()
        {
            int left = And();
            while (Take(">"))
            {
                left = Add(Op.Within, left, And());
            }

            return left;
        }

        int And()
        {
            int left = Unary();
            while (Take("&&"))
            {
                left = Add(Op.And, left, Unary());
            }

            return left;
        }

        int Unary() => Take("!") ? Add(Op.Not, Unary()) : Primary();

        int Primary()
        {
            if (Take("("))
            {
                int inner = Or();
                if (!Take(")"))
                {
                    throw Error("expected ')'");
                }

                return inner;
            }
            int name = Name();
            if (Take("=="))
            {
                return Add(Op.Equal, name, Name());
            }

            if (Take("!="))
            {
                return Add(Op.NotEqual, name, Name());
            }

            return Add(Op.Name, name);
        }

        int Name()
        {
            SkipSpace();
            int start = Pos;
            while (Pos < text.Length && (char.IsLetterOrDigit(text[Pos]) || text[Pos] is '_' or '-' or '.' or ':'))
            {
                Pos++;
            }

            if (Pos == start)
            {
                throw Error(Pos < text.Length ? $"expected a name, found '{text[Pos]}'" : "expected a name");
            }

            return KeyContexts.Id(text.Substring(start, Pos - start));
        }
    }
}
