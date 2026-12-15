using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Harbor.Probes;

public static class BookingProbes
{
    static readonly Tokens T = Tokens.Desk;

    public static void Register()
    {
        Runner.Add("booking.focus-within", Outcome.Holds, "Focus in the composite's field lights its border (a state) and its label (a signal)", () =>
        {
            var app = new Booking();
            return Kit.Window(app.Build, w =>
            {
                string before = $"{Kit.Hex(app.Composite.Style.BorderColor)} {Kit.Hex(app.DraughtLabel.Style.TextColor)}";
                w.Click(app.DraughtField);
                bool lit = Kit.Near(app.Composite.Style.BorderColor, T.Brand) && Kit.Near(app.DraughtLabel.Style.TextColor!.Value, T.Brand);
                string during = $"{Kit.Hex(app.Composite.Style.BorderColor)} {Kit.Hex(app.DraughtLabel.Style.TextColor)}";
                w.Click(app.VesselField);
                return new(lit && Kit.Near(app.Composite.Style.BorderColor, T.Line), $"border and label: {before} → {during} → {Kit.Hex(app.Composite.Style.BorderColor)} {Kit.Hex(app.DraughtLabel.Style.TextColor)}");
            });
        });

        Runner.Add("booking.invalid", Outcome.Holds, "Submitting an invalid form focuses the first bad field, styles and names every error, and does not send", () =>
        {
            var app = new Booking();
            return Kit.Window(app.Build, w =>
            {
                w.Click(w.Get(Role.Button, "Request berth")).Advance(TimeSpan.FromMilliseconds(200));
                var field = w.Get(Role.TextField, "Vessel");
                bool red = Kit.Near(app.Composite.Style.BorderColor, T.Bad);
                return new(app.Sent == 0 && app.VesselField.IsFocused && field.Has(AccessStates.Invalid) && red && field.Description == "Name the vessel",
                    $"sent={app.Sent}, vessel focused={app.VesselField.IsFocused}, described \"{field.Description}\", composite border {Kit.Hex(app.Composite.Style.BorderColor)}");
            });
        });

        Runner.Add("booking.popup.focus", Outcome.Holds, "The unit popup takes focus, Escape closes it and focus returns to the trigger; the composite stays lit throughout", () =>
        {
            var app = new Booking();
            return Kit.Window(app.Build, w =>
            {
                w.Click(app.Trigger).Advance(TimeSpan.FromMilliseconds(100));
                bool open = app.Open.Peek(), inside = w.Query(Role.Dialog, "Unit") is not null, moved = !app.Trigger.IsFocused;
                bool lit = app.Composite.States().HasFlag(NodeStates.FocusWithin);
                w.Key(Key.Escape).Advance(TimeSpan.FromMilliseconds(100));
                return new(open && inside && moved && lit && !app.Open.Peek() && app.Trigger.IsFocused, $"open={open}, dialog named Unit={inside}, focus moved in={moved}, composite FocusWithin={lit}; after Escape open={app.Open.Peek()}, trigger focused={app.Trigger.IsFocused}");
            });
        });

        Runner.Add("booking.popup.outside", Outcome.Holds, "A press outside closes the popup", () =>
        {
            var app = new Booking();
            return Kit.Window(app.Build, w =>
            {
                w.Click(app.Trigger).Advance(TimeSpan.FromMilliseconds(100)).Click(new Point(900, 600)).Advance(TimeSpan.FromMilliseconds(100));
                return new(!app.Open.Peek(), $"open={app.Open.Peek()}");
            });
        });

        Runner.Add("booking.ime.commit", Outcome.Holds, "Composed text shows while composing and one commit leaves exactly the committed text", () =>
        {
            var app = new Booking();
            return Kit.Window(app.Build, w =>
            {
                app.VesselField.Focus();
                w.Draw();
                w.Window.Dispatch(new CompositionEvent("か"));
                w.Window.Dispatch(new CompositionEvent("かも"));
                w.Draw();
                string composing = app.Vessel.Peek();
                foreach (var r in "鴨".EnumerateRunes())
                {
                    w.Window.Dispatch(new TextInputEvent(r));
                }

                w.Draw();
                return new(app.Vessel.Peek() == "鴨", $"the bound signal read \"{composing}\" while composing, \"{app.Vessel.Peek()}\" after the commit");
            });
        });

        Runner.Add("booking.ime.commit.same", Outcome.Holds, "Committing exactly the composed text reaches accessibility", () => Same(static (w, _) =>
        {
            foreach (var r in "かな".EnumerateRunes())
            {
                w.Window.Dispatch(new TextInputEvent(r));
            }
        }));

        Runner.Add("booking.ime.signal.same", Outcome.Holds, "An app setting a composing field to the text being composed reaches accessibility", () => Same(static (_, value) => value.Value = "かな"));

        Runner.Add("booking.ime.signal", Outcome.Holds, "A bound signal holds only committed text while an input method composes", () =>
        {
            var app = new Booking();
            return Kit.Window(app.Build, w =>
            {
                app.VesselField.Focus();
                w.Draw();
                w.Window.Dispatch(new CompositionEvent("かも"));
                w.Draw();
                return new(app.Vessel.Peek().Length == 0, $"the signal reads \"{app.Vessel.Peek()}\" before anything is committed, so validators and autosave never see the preedit");
            });
        });

        Runner.Add("booking.ime.submit", Outcome.Holds, "Leaving the field while composing keeps one consistent value", () =>
        {
            var app = new Booking();
            return Kit.Window(app.Build, w =>
            {
                app.VesselField.Focus();
                w.Draw();
                w.Window.Dispatch(new CompositionEvent("かも"));
                w.Click(app.DraughtField);
                string signal = app.Vessel.Peek(), field = app.VesselField.Text, tree = w.Get(Role.TextField, "Vessel").Value ?? "";
                return new(signal == field && field == tree, $"signal \"{signal}\", field \"{field}\", accessibility \"{tree}\"");
            });
        });

        Runner.Add("booking.ime.password-manager", Outcome.Holds, "Setting a value by accessibility while composing leaves field, signal and tree agreeing (issue 27)", () => ComposeThenSet());

        Runner.Add("booking.viewport", Outcome.Holds, "In a 380×230 window the popup stays inside the window", () =>
        {
            var app = new Booking();
            return Kit.Window(app.Build, w =>
            {
                w.Click(app.Trigger).Advance(TimeSpan.FromMilliseconds(100));
                var b = app.Positioner.WindowBounds().Box;
                return new(b.X >= 0 && b.Y >= 0 && b.Right <= 380 && b.Bottom <= 230, $"popup at {b.X:0},{b.Y:0} size {b.Width:0}×{b.Height:0}");
            }, 380, 230);
        });

        Runner.Add("booking.popup.scaled", Outcome.Fails, "Inside a scaled ancestor the popup opens beside the trigger as drawn", () =>
        {
            var app = new Booking { Around = Transform.Scale(1.4f) };
            return Kit.Window(app.Build, w =>
            {
                var card = app.Composite.Parent.Parent;
                while (card.Style.Width.Value != 340)
                {
                    card = card.Parent;
                }

                var c = card.WindowBounds().Box;
                var t = app.Trigger.WindowBounds().Box;
                float cx = c.X + c.Width / 2, cy = c.Y + c.Height / 2;
                var drawn = new Bounds(cx + (t.X - cx) * 1.4f, cy + (t.Y - cy) * 1.4f, t.Width * 1.4f, t.Height * 1.4f);
                w.Click(new Point(drawn.X + drawn.Width / 2, drawn.Y + drawn.Height / 2)).Advance(TimeSpan.FromMilliseconds(100));
                if (!app.Open.Peek())
                {
                    return new(false, "a click on the drawn trigger did not open it");
                }

                var p = app.Positioner.WindowBounds().Box;
                float gap = p.Y - drawn.Bottom;
                return new(MathF.Abs(gap - 4) < 2, $"the click lands on the drawn trigger, which ends at y={drawn.Bottom:0}; the popup is placed at y={p.Y:0}, {-gap:0} px inside it");
            });
        });

        Runner.Add("booking.field.error-summary", Outcome.Fails, "The form offers a summary or group part that names every error", () =>
        {
            var parts = typeof(Form).GetMethods().Concat(typeof(FormField).GetMethods()).Where(static m => m.ReturnType == typeof(Node)).Select(static m => m.DeclaringType!.Name + "." + m.Name).Distinct();
            return new(parts.Any(static p => p.Contains("Summary", StringComparison.Ordinal) || p.Contains("Group", StringComparison.Ordinal)), "parts: " + string.Join(", ", parts));
        });
    }

    static Finding Same(Action<TestWindow, Signal<string>> finish)
    {
        Node field = default;
        var value = Signal("");
        return Kit.Bare(() => Div().P(20).Child(field = TextField(value, "").Label("Name")), w =>
        {
            field.Focus();
            w.Draw();
            w.Window.Dispatch(new CompositionEvent("かな"));
            w.Draw();
            string during = w.Tree.Get(Role.TextField).Value ?? "";
            finish(w, value);
            w.Draw();
            string tree = w.Tree.Get(Role.TextField).Value ?? "";
            return new(field.Text == "かな" && tree == field.Text, $"accessibility read \"{during}\" while composing; then field \"{field.Text}\", signal \"{value.Peek()}\", accessibility \"{tree}\"");
        });
    }

    static Finding ComposeThenSet()
    {
        Node field = default;
        var value = Signal("start");
        return Kit.Bare(() => Div().P(20).Child(field = TextArea(value).Label("Note")), w =>
        {
            field.Focus();
            w.Draw();
            var rng = new Random(20801038);
            int bad = 0, tried = 0;
            string first = "";
            for (int step = 0; step < 4000; step++)
            {
                string did;
                switch (rng.Next(6))
                {
                    case 0: w.Window.Dispatch(new CompositionEvent("かな")); did = "compose かな"; break;
                    case 1: w.Window.Dispatch(new CompositionEvent("")); did = "cancel composition"; break;
                    case 2: w.Window.DoAccessAction(field, AccessAction.SetValue, "かな"); did = "SetValue かな"; break;
                    case 3: w.Window.DoAccessAction(field, AccessAction.SetValue, ""); did = "SetValue empty"; break;
                    case 4: value.Value = rng.Next(2) == 0 ? "" : "かな"; did = "signal"; break;
                    default: w.Window.Dispatch(new KeyDownEvent(Key.Z, PlatformConventions.Current.ToggleModifier)); did = "undo"; break;
                }

                w.Draw();
                tried++;
                string tree = w.Tree.Get(Role.TextArea).Value ?? "";
                if (tree != field.Text || value.Peek() != field.Text)
                {
                    bad++;
                    if (first.Length == 0)
                    {
                        first = $"step {step} ({did}): field \"{field.Text}\", signal \"{value.Peek()}\", accessibility \"{tree}\"";
                    }
                }
            }

            return new(bad == 0, bad == 0 ? $"{tried} steps agree" : $"{bad} of {tried} steps disagree; first at {first}");
        });
    }
}
