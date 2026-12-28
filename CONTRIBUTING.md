# Contributing to Pdnd.Metadata

Thank you for considering contributing to **Pdnd.Metadata**! Every contribution helps make PDND interoperability easier for the .NET community.

## How to Contribute

### Reporting Bugs

- Open an [issue](https://github.com/italia/pdnd-metadata-dotnet/issues) with a clear title and description.
- Include the .NET version, OS, and steps to reproduce.
- If applicable, include a minimal code sample or test case.

### Suggesting Features

- Open an [issue](https://github.com/italia/pdnd-metadata-dotnet/issues) describing the use case and expected behavior.
- If you have a design proposal, include it in the issue description.

### Pull Requests

1. **Fork** the repository, create your branch from `develop`, and open the pull request against `develop`. `main` only receives releases.
2. **Add tests** for any new functionality.
3. **Ensure all tests pass** by running the test command below.
4. **Follow the existing coding style** — the project uses `sealed` classes, `record` types, nullable reference types, and XML doc comments on all public APIs.
5. **Keep changes focused** — one feature or fix per PR.
6. **Update documentation** if your change affects public API or behavior, and add an entry under `[Unreleased]` in the [changelog](CHANGELOG.md).
7. **Write commit messages** following [Conventional Commits](https://www.conventionalcommits.org/). CI checks them.

### Development Setup

You need the .NET 10 SDK, which `global.json` selects, and the .NET 8 runtime to run the tests on both target frameworks.

```bash
git clone https://github.com/italia/pdnd-metadata-dotnet.git
cd pdnd-metadata-dotnet
git checkout develop
dotnet build Pdnd.Metadata.slnx
dotnet test --solution Pdnd.Metadata.slnx
```

To try the library, run the sample and send the requests in `samples/Pdnd.Metadata.SampleApi/Pdnd.Metadata.SampleApi.http`:

```bash
dotnet run --project samples/Pdnd.Metadata.SampleApi --launch-profile http
```

### Dependencies

Every project has a `packages.lock.json`, and CI restores in locked mode. When you add or update a package, run `dotnet restore Pdnd.Metadata.slnx` and commit the updated lock files, otherwise CI fails with `NU1004`.

### Public API and Specification

- The build compares the public API with the last published version and fails with a `CP` error when a change breaks compatibility.
- A change to the extracted keys also needs the [specification](spec/PDND_METADATA_SCHEMA.md), the [conformance vectors](spec/vectors/vectors.json), and the [Python reference implementation](spec/reference/python/).

### Code Style

- Run `dotnet format Pdnd.Metadata.slnx` before committing. CI rejects unformatted code.
- Use `sealed` for classes that are not designed for inheritance.
- Prefer `record` types for immutable data.
- Enable nullable reference types.
- Add XML doc comments on all public members.
- Follow the existing naming conventions in `PdndMetadataKeys` for new canonical keys.

## Code of Conduct

This project follows the [Contributor Covenant Code of Conduct](CODE_OF_CONDUCT.md). By participating, you are expected to uphold this code.

## License

By contributing, you agree that your contributions will be licensed under the [MIT License](LICENSE).
