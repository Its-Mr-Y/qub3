using System;

static class Program
{
    static int Main()
    {
        try
        {
            CombatChecks.Run();
            DeathPresentationTests.Run();
            ClientChecks.Run();
            ClockChecks.Run();
            IntegrationChecks.Run();
            WorkerWeaponReadoutChecks.Run();
            WeaponReadoutChecks.Run();
            Console.WriteLine("PASS integrated portable CombatChecks");
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
