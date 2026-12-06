# Harmony reference

Copy of the Harmony documentation (third-party) kept for offline reference while writing patches.

* [Harmony Library Reference (AI-Optimized)](harmony-docs-summary.md) - Third-Party Reference notes: Harmony Library Reference (AI-Optimized).

## Full Harmony documentation

* [Annotations](full/annotations.md) - Instead of writing a lot of reflection code you can use annotations to define your original and patch methods in a declarative way.
* [Basics](full/basics.md) - In order to use Harmony to change the original applications functionality, you need to
* [Execution Flow](full/execution.md) - Patching a method does not override any previous patches that other users of Harmony apply to the same method.
* [Introduction](full/intro.md) - Harmony - a library for patching, replacing and decorating .NET methods during runtime.
* [Patching](full/patching-auxiliary.md) - If you use manual patching, you are in full control of your state and the execution and handling of extra resources and logic.
* [Patching](full/patching-edgecases.md) - Patching at runtime is very flexible.
* [Patching](full/patching-finalizer.md) - A finalizer is a method that makes Harmony wrap the original and all other patches in a try/catch block.
* [Patching](full/patching-injections.md) - Each patch method (except a transpiler) can get all the arguments of the original method as well as the instance if the original method is not static and the return value.
* [Patching](full/patching-postfix.md) - A postfix is a method that is executed after the original method.
* [Patching](full/patching-prefix.md) - A prefix is a method that is executed before the original method.
* [Patching](full/patching-transpiler-codes.md) - The workhorse of a transpiler is the type CodeInstruction.
* [Patching](full/patching-transpiler-matcher.md) - One of the most useful tool for transpiler is the CodeMatcher.
* [Patching](full/patching-transpiler.md) - A transpiler is not a patch method that is executed at runtime when the Original method is called.
* [Patching](full/patching.md) - In order to provide your own code to Harmony, you need to define methods that run in the context of the original method.
* [Priorities](full/priorities.md) - With Harmony, the order of patches is not linear.
* [Patching](full/reverse-patching.md) - A reverse patch is a stub method in your own code that "becomes" the original or part of the original method so you can use that yourself.
* [Introduction](full/toc.md) - Third-Party Reference notes: Introduction.
* [Utilities](full/utilities.md) - To simplify reflections, Harmony has a helper class called AccessTools.
