# Contributing to Maptor

Thank you for considering contributing to Maptor! 🎉
Your contributions help make Maptor a powerful, reliable, and community-driven GIS solution for .NET developers.

## 📋 How Can You Contribute?
We welcome all kinds of contributions, including but not limited to:
  - **Bug Reports** – Found an issue? Report it with steps to reproduce.
  - **Feature Requests** – Got an idea? Open a discussion or issue.
  - **Code Contributions** – Implement fixes, new features, or refactor for better performance.
  - **Documentation** – Improve README, tutorials, XML docs, or add usage examples.
  - **Testing** – Write unit/integration tests to ensure quality.

---

## 🧩 Project Structure
The core code resides in the src/ folder. Here’s an overview:

```
src/
 ├── Core/             # IRI.Maptor.Core.*: core spatial operations, models, formats and analysis (netstandard2.1)
 ├── Infrastructure/   # IRI.Maptor.Infrastructure.*: persistence, database and platform adapters
 └── Presentation/     # IRI.Maptor.Presentation.*: WPF map viewer and components (plus MAUI and Blazor)
```

Next to it: `tests/` (xUnit), `samples/` (one folder and README per sample), `tools/` and `docs/`.
Each project has its own `README.md`; update it together with the code it describes.

---

## 🧪 Testing Guidelines
  - All new features and bug fixes must include tests.
  - Use xUnit (or the existing testing framework) for unit tests.
  - Place tests under the tests/ folder, following the structure of the src/ code.

---

## 🔍 Code Style
  - Follow .NET Coding Conventions (PascalCase for classes, camelCase for locals).
  - Use XML documentation comments for public classes and methods.
  - Keep methods small and focused.
  - Run `dotnet format` on the projects you changed before committing.

---

## 🏗 Commit Messages

Use clear and descriptive commit messages. Preferred format:

```scss
type(scope): short description
```
Examples:
  - `fix(core): correct coordinate transformation in UTM`
  - `feat(viewer): add zoom-to-layer functionality`
  - `docs(readme): update installation instructions`

See [Commit Message Conventions](.github/COMMIT_CONVENTION.md)

--- 

## 🔄 Pull Request Process
1. Work on a branch made from **`develop`** and open the pull request against `develop`. `master` only takes
   releases: a push to it publishes the NuGet packages.
2. Ensure your branch is **up to date** with develop:

```git pull origin develop```

3. **Run all tests** and verify the build passes.
4. Submit a **Pull Request (PR)** to `develop` with:
    - A descriptive title
    - A detailed explanation of what you changed and why
    - Reference to related issues (if any)
5. Wait for **review and feedback**.
6. After approval, your PR will be merged into `develop`; it reaches `master` with the next release.

---

## 💬 Communication
  - Use GitHub Issues for bug reports and feature requests.
  - For discussions, join the GitHub Discussions.

--- 

## ❤️ Thank You!

Your contributions make Maptor better for everyone!
