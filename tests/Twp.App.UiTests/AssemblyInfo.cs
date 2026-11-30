// The UI tests share one Avalonia UI thread: a test waiting (pumping the dispatcher) must not run another test's body
// inside its wait. All tests in one collection: one at a time.
[assembly: Xunit.CollectionBehavior(Xunit.CollectionBehavior.CollectionPerAssembly)]
