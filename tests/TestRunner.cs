using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace CampusLogin.Tests {
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class TestAttribute : Attribute { public string Group; public TestAttribute(string group) { Group = group; } }
    public static class Check {
        public static void Equal<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception("Expected " + expected + ", got " + actual); }
        public static void True(bool value) { if (!value) throw new Exception("Expected true"); }
        public static void Throws<T>(Action action) where T:Exception { try { action(); } catch(T) { return; } throw new Exception("Expected " + typeof(T).Name); }
    }
    public static class TestRunner {
        [STAThread] public static int Main(string[] args) {
            System.Windows.Forms.Application.EnableVisualStyles();
            System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);
            var group = args.Length == 0 ? "all" : args[0]; int count = 0, failed = 0;
            foreach(var method in Assembly.GetExecutingAssembly().GetTypes().SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))) {
                var test = (TestAttribute)Attribute.GetCustomAttribute(method, typeof(TestAttribute));
                if(test!=null&&group=="all"&&test.Group=="platform") { Console.WriteLine("NOT RUN: " + method.Name + " (run platform group in an interactive Windows user profile)"); continue; }
                if(test == null || (group != "all" && group != test.Group)) continue;
                count++;
                try { method.Invoke(null, null); } catch(Exception ex) { failed++; Console.WriteLine("FAIL " + method.Name + ": " + (ex.InnerException ?? ex)); }
            }
            Console.WriteLine("Tests: " + count + "; passed: " + (count-failed) + "; failed: " + failed);
            return count == 0 || failed != 0 ? 1 : 0;
        }
    }
}
