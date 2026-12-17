using System.Globalization;
using Twin.Headless;
using Twin.Sim.Events;
using Twin.Sim.Geometry;

namespace Twin.Sim.Tests.Replay;

/// <summary>
/// A listed event reads the same on every machine (backlog 0015, "Replay tools", RT8): numbers inside the event use a dot,
/// like the time column, whatever the culture of the machine that prints it.
/// </summary>
public class EventListingCultureTests
{
    [Fact]
    public void RT8_a_listed_event_uses_a_dot_as_the_decimal_mark_on_a_finnish_machine()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fi-FI");
        try
        {
            var line = EventFilter.Format(new FiredUpon(0.5, "a", "red-1", new Vec2(1, 1), Radius: 25.5));

            Assert.Contains("t=   0.50 s", line, StringComparison.Ordinal);
            Assert.Contains("25.5", line, StringComparison.Ordinal);
            Assert.DoesNotContain("25,5", line, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
