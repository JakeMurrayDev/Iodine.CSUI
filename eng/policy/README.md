# Allowed suppressions

Each line of `allowed-suppressions.txt` is `path|id`: a suppression the policy tests accept, reviewed here.

- `.editorconfig|RS0026`, `.editorconfig|RS0027`: PublicApiAnalyzers' rules against several public overloads with
  optional parameters protect binary compatibility once an API has shipped. Iodine.CSUI hasn't shipped; its overload
  sets (`TextField(signal, placeholder)` beside `TextField(text, placeholder, changed:)`) are designed for call sites,
  and `PublicAPI.*.txt` still shows every change. Revisit before 1.0.
- `Directory.Build.props|WarningsNotAsErrors`: IL3000 and IL3002, only in a Native AOT publish, stay warnings rather
  than errors. Six of them come from Silk.NET's native library loader (`DefaultPathResolver` reading an assembly's
  location and the dependency context), which finds the libraries beside the executable anyway. They can't be fixed
  here, and CI's AOT step fails unless the warnings are exactly those six, so a new one from this code still fails.
