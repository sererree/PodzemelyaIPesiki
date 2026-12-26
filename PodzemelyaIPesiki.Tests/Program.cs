using PodzemelyaIPesiki.Tests;

RulesTests.Run();
await NetworkTests.RunAsync();





namespace PodzemelyaIPesiki.Tests
{
    public static class Check
    {
        public static int Passed;

        public static void That(bool condition, string what)
        {
            if (!condition) throw new Exception("ПРОВАЛ: " + what);
            Passed++;
        }

        public static void Throws(Action action, string what)
        {
            try { action(); }
            catch (PodzemelyaIPesiki.Shared.RuleException) { Passed++; return; }
            throw new Exception("ПРОВАЛ: " + what);
        }
    }
}
