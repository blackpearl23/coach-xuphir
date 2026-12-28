using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

// Runner NUnit minimal (refleksi): [Test], [TestCase], [SetUp], [TearDown].
public static class Runner
{
    public static int Main(string[] args)
    {
        var filter = args.FirstOrDefault();
        int pass = 0, fail = 0;
        var sw = Stopwatch.StartNew();
        var types = typeof(Runner).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.GetMethods().Any(IsTest))
            .OrderBy(t => t.Name);
        foreach (var type in types)
        {
            var setUp = type.GetMethods().FirstOrDefault(m => m.GetCustomAttribute<SetUpAttribute>() != null);
            var tearDown = type.GetMethods().FirstOrDefault(m => m.GetCustomAttribute<TearDownAttribute>() != null);
            foreach (var method in type.GetMethods().Where(IsTest).OrderBy(m => m.MetadataToken))
            {
                var cases = method.GetCustomAttributes<TestCaseAttribute>().Select(c => c.Arguments).ToList();
                if (cases.Count == 0) cases.Add(Array.Empty<object>());
                foreach (var caseArgs in cases)
                {
                    var name = $"{type.Name}.{method.Name}" + (caseArgs.Length > 0 ? $"({string.Join(", ", caseArgs.Select(a => a is string s ? $"\"{s}\"" : a))})" : "");
                    if (filter != null && !name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                    var instance = Activator.CreateInstance(type);
                    try
                    {
                        setUp?.Invoke(instance, null);
                        method.Invoke(instance, caseArgs);
                        tearDown?.Invoke(instance, null);
                        pass++;
                        Console.WriteLine($"  ok    {name}");
                    }
                    catch (TargetInvocationException e)
                    {
                        fail++;
                        var inner = e.InnerException ?? e;
                        Console.WriteLine($"  GAGAL {name}\n        {inner.GetType().Name}: {inner.Message.Trim().Replace("\n", "\n        ")}");
                    }
                }
            }
        }
        Console.WriteLine($"\n{pass} lolos, {fail} gagal ({sw.ElapsedMilliseconds} ms)");
        return fail == 0 ? 0 : 1;
    }

    private static bool IsTest(MethodInfo m)
        => m.GetCustomAttribute<TestAttribute>() != null || m.GetCustomAttributes<TestCaseAttribute>().Any();
}
