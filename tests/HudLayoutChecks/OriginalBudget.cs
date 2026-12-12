// Exact native Draw row-admission statements from accepted source6fb955f.
// Transplanted math only, not execution of Unity GUI or browser layout.
partial class Program
{
    // Transplanted original Draw admission statements; NOT execution of Unity GUI.Draw.
    static (int rows, bool arrival) OriginalBudget(int gateCount, bool ArrivalVisible, float height)
    {
        if (height < 48)
            return (0, false);
        var bounds = (height: height, unused: 0);
        float y = 30;
        bool shown = false;
        if (ArrivalVisible && y + 22 <= bounds.height - 5)
        {
            shown = true;
            y += 24;
        }
        int rows = 0;
        for (int i = 0; i < gateCount; i++)
        {
            if (y + 42 > bounds.height - 5)
                break;
            rows++;
            y += 44;
        }
        return (rows, shown);
    }
}
