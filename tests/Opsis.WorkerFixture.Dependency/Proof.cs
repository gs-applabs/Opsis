namespace Opsis.WorkerFixtureDependency;
public static class Proof
{
    public static string Read() => Environment.ProcessId.ToString() + "|" + typeof(Proof).Assembly.Location;
}
