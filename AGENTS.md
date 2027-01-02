# Agent Guidance

_Working draft: add to or refine these conventions as the project evolves._

## Consistency

- Follow the established patterns and templates in the repository, especially for controllers and API behavior. Avoid one-off approaches; when a deviation is necessary, explain why.
- Read nearby code before changing a feature and keep related call sites consistent.
- UI consistency is one of the most important rules. Before building a page or control, find how the app already does the same thing and reuse it. For example, nested pages use `SettingsHeading`.

## Code quality

In order of importance:

1. **Readability.** It matters most, and it makes the rest easier.
2. **Maintainability.** Keep code modular and broken down as small as possible without becoming convoluted.
3. **Robustness.** Avoid brittle patterns.

- Put one type in each file.
- Give types and members only the visibility they need.
- Write comments for what the code cannot say, such as reasons, units, allowed values and what a null means. Do not repeat the name of the thing being commented.
- Remove unused code.

## Server

- The server is layered: `BudgetBoard.Database` is the core, `BudgetBoard.Service` builds on it, and `BudgetBoard.WebAPI` builds on both. Do not make an inner layer depend on an outer one.
- Configure each entity in its own file in `BudgetBoard.Database/Data/Configurations/`.
- Use an enum for a fixed set of values, not strings. Convert between enums and text with `EnumText<T>`.
- Group services, helpers and models in folders by area (such as `Accounts`, `Budgets` or `Transactions`). Split a large service into partial class files by responsibility, such as `BudgetService.Rollover.cs`, and break long methods into smaller named ones.
- Parse and compare stored, provider and rule values independently of the user's language: use the invariant culture and ordinal comparisons.
- Load only the data an operation needs. Do not load all of a user's transactions to work on a few.
- `Transaction`, `Account`, `Institution` and `Asset` are soft deleted. Exclude deleted items where they should not appear, make deleting and restoring safe to repeat, and only affect the item's own children.
- Make changes to balances inside `BalanceLock`, and load the balances after taking the lock, so that simultaneous requests cannot overwrite each other.

## Testing

- Prefer the existing system/integration-test approach. Before adding a separate test harness or testing project, check whether existing system tests cover the behavior and avoid duplicating them unless no existing system test exercises the same endpoint or user flow.
- Add focused tests for behavior that is new or not already covered. For a bug fix, add a test that fails without the fix.
- Aim for 100% test coverage on each server project, or as close to it as possible (`dotnet test --collect:"XPlat Code Coverage"`).
- Tests that need PostgreSQL use `PostgreSqlFact` and are skipped unless `BUDGET_BOARD_TEST_POSTGRES_CONNECTION_STRING` is set. Run them when changing database behavior.

## Client

- The client uses React, TypeScript, Mantine, React Query, and `lucide-react`. Reuse existing providers and query hooks. Use `@teelur/budget-board-ui` for shared controls and typography it provides (such as `Button`, `Progress`, `Alert`, `ActionIcon`, `BodyText`, and `HeadingText`); use Mantine for layout primitives and components without a shared counterpart. Add new components to BBUI, where the styling lives. A composite that only arranges BBUI pieces, with no styling beyond layout, can live in `client/src/components/`.
- Use BBUI semantic color tokens and the active BBUI theme profile exclusively for client feature colors. Do not hardcode palette values or take feature colors from Mantine's palette.
- Keep page components focused on state and composition. Extract substantial sections that have their own state or are reused; keep each component focused on one responsibility.
- Follow the existing structure: PascalCase component folders, one component per file, camelCase helper files, and no barrel `index.ts` files. Follow nearby export conventions.
- Keep domain model interfaces in `client/src/models/` and prefix them with `I`; name component prop interfaces `<ComponentName>Props` without the prefix. Use separate request and response types where appropriate.
- Use `useAuth()`'s `request()` for HTTP calls; do not call Axios directly. Prefer existing React Query hooks/providers, with query-key constants in `client/src/helpers/requests.ts`.
- Use `@mantine/form` and keep validation with the field definitions. Use `useField` by default; use `useForm` when fields validate together or depend on each other. Use CSS Modules for component styles, Mantine props for layout, and existing CSS variables for design tokens; do not introduce Tailwind.
- Show individual settings as flat rows with no card: medium-weight title and small secondary description on the left, control on the right, without the input's built-in label. Use dividers only between unrelated settings. Managed lists and widget settings popups are exceptions.
- Save independent settings when they change: selects and checkboxes on change, typed fields on leaving the field. Give settings that only make sense together a Save button.
- Make a grouped form (password, two-factor, backup schedule, account connection token) one row with a button that opens it in a popup. Add forms for managed lists open in a popup from a button beside the section heading.
- Use a checkbox for on/off settings, never a button that shows the current state. Give every input its own visible label. Actions are a compact button in the control position, and warnings go below the description.
- Show a small fixed set of options as checkboxes, grouped if useful. Use `MultiSelect` for long or user-defined lists.
- When editing, leave saved secrets blank and treat blank as unchanged. Removing a saved secret needs an explicit control.
- Use `useTranslation()` for rendered text, snake_case translation keys, and resource files rather than hardcoded user-visible strings. Add new client keys only to `client/public/locales/en-us/translation.json`; do not modify other locale files.
- Keep client tests in `client/tests/` and use the existing Node test runner for focused pure-helper/business-logic tests. Avoid adding a separate test harness when the existing one covers the behavior.
- Run client checks from `client/`: `yarn test` and `yarn build`; use Prettier on changed files.

## Documentation

- Keep README feature mentions brief. Put setup, API, security, and delivery details in user documentation.
- Track planned v4 documentation in `local-notes/V4_FEATURES.md` until the user docs are written.

## Deployment

- Budget Board is self-hosted and distributed as Docker containers. Make sure features and configuration fit a user-managed deployment, and document required container settings.

## Notifications

- Outbound notifications are best-effort: dispatch after the business operation commits, await a single delivery attempt with a 3-second timeout, and log failures without failing or rolling back the operation. If a notification fails, log the target name, HTTP status or exception type, and elapsed time at Warning level, without logging the webhook URL or any secret values. Return the business operation's normal success response.
- Do not add an outbox, retries, or delivery history unless the requirements change.
- Store webhook configuration as normal database JSON without application-level encryption. Database-wide encryption is a separate future feature. Webhook secrets and tokens must be write-only: never return them in API responses or client views after creation; return a masked value instead.
