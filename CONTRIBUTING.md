# Contributing to Budget Board

Budget Board welcomes contributions from the community.

Contributing comes in many forms, whether it's reporting bugs, suggesting features, improving documentation, suggesting translations, or submitting code changes. This document provides guidelines and instructions for contributing to the project.

## Ways to Contribute

- **Bug reports** — Open an [issue](https://github.com/teelur/budget-board/issues/new?template=bug_report.md) with information about the bug, steps to reproduce it, and any relevant screenshots or logs.
- **Feature requests** — Start a [discussion](https://github.com/teelur/budget-board/discussions/categories/feature-requests) or add to existing requests. I will typically prioritize features that have more community interest, so upvoting and commenting on existing discussions is a great way to help drive the direction of the project.
- **Documentation** — If you find any gaps or inaccuracies in the documentation, you can open a PR in the [documentation repo](https://github.com/teelur/budget-board-docs).
- **Translations** — Help translate the app at [Weblate](https://hosted.weblate.org/engage/budget-board/). No code required.
- **Code contributions** — See below.

## Code Contributions

### Before You Start

Before you start working on code changes, please create a feature request discussion first. This helps to align on the approach and ensure that your efforts will be in line with the project's goals and roadmap. Indicate you are willing to work on the feature, and an issue will be created and assigned to you, when it's ready to be worked on.

For simple tweaks or bugfixes, you can skip the discussion step and open a PR directly. But for larger features or changes, it's important to follow the process to ensure your work will not be rejected.

## Development Setup

### Client Changes

#### Prerequisites

You will need to install the following software to run the client locally:

- Node.js
- npm
- yarn

#### Running the Client Locally

1. Clone the repository and navigate to the client directory.
2. Run `yarn install` to install dependencies.
3. Run `yarn run dev` to start the development server.
4. The client will be available at `http://localhost:5173`.

### Server Changes

#### Prerequisites

You will need to install the following software to run the server locally:

- .NET 10 SDK
- PostgreSQL

#### Running the Server Locally

1. Clone the repository and navigate to the `server/BudgetBoard.WebAPI` directory.
2. You will need to set up a local PostgreSQL database and get the connection string for it.
3. Update the .NET secrets with the connection details for your local database. See below for the required secrets.
4. Run `dotnet run` to start the server.

#### Secrets

You will need to add these values to the .NET user-secrets file for the `BudgetBoard.WebAPI` project.

##### Required .NET User Secrets

| Variable            | Description                                                  |
| ------------------- | ------------------------------------------------------------ |
| `CLIENT_ADDRESS`    | URL of the frontend for CORS (e.g., `http://localhost:5173`) |
| `POSTGRES_HOST`     | PostgreSQL host (e.g., `localhost`)                          |
| `POSTGRES_DATABASE` | PostgreSQL database name (e.g., `budgetboard`)               |
| `POSTGRES_USER`     | PostgreSQL username                                          |
| `POSTGRES_PASSWORD` | PostgreSQL password                                          |
| `POSTGRES_PORT`     | PostgreSQL port (default: `5432`)                            |

### Running the Full Stack with Docker

To build and run the client, server, and database from your local source, run this from the repository root:

```bash
docker compose -f deploy/compose.yml -f compose.dev.yml --env-file deploy/compose.env up --build
```

The client will be available at `http://localhost:6253`.

The development stack has its own database volume, so it does not touch the data of a release stack. Both use ports `6253` and `6252`, so stop one before starting the other.

### Changing the Deployment Setup

Make changes to `compose.yml` and `compose.env` in the `deploy/` directory. It holds the setup for the next release.

The `compose.yml` and `compose.env` in the repository root match the latest published release. Publishing a release opens a pull request that copies the files from `deploy/` to the root. Any other pull request that changes the root files fails a check unless a maintainer adds the `release` label.

### Publishing a Release

Releases are immutable once published, so the Compose files have to be attached first.

1. Create the release on GitHub and save it as a draft. Set its target to the branch being released.
2. Run the **Attach Release Files** workflow from the Actions tab, giving it the release's tag.
3. Check that `compose.yml` and `compose.env` are attached to the draft, then publish it.

If the draft's target changes after step 2, run the workflow again. Do not mark a patch for an older major version as the latest release, or the latest download will move back to it.

