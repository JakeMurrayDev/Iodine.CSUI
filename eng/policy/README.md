# Allowed suppressions

Each line of `allowed-suppressions.txt` is `path|id`: a suppression the policy tests accept, reviewed here.

- `.editorconfig|RS0026`, `.editorconfig|RS0027`: PublicApiAnalyzers' rules against several public overloads with
  optional parameters protect binary compatibility once an API has shipped. Iodine.CSUI hasn't shipped; its overload
  sets (`TextField(signal, placeholder)` beside `TextField(text, placeholder, changed:)`) are designed for call sites,
  and `PublicAPI.*.txt` still shows every change. Revisit before 1.0.
- `Directory.Build.props|NoWarn`: held while the public API's XML documentation is completed; removed with it.
