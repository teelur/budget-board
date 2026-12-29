<div align="center" width="100%">
  <img src="../client/src/assets/logo/budget-board-hero.svg" alt="Budget Board" height="100" />
</div>

---

[![GitHub Release](https://img.shields.io/github/v/release/teelur/budget-board)](https://github.com/teelur/budget-board/releases)

A simple app for tracking monthly spending and working towards financial goals. I created this app to be a self-hosted alternative to the now-shut-down personal finance app Mint.

[Live demo](https://demo.budgetboard.net) | [Documentation](https://budgetboard.net/) | [Releases](https://github.com/teelur/budget-board/releases)

<img width="90%" alt="Dashboard" src="../img/budget-board-dashboard.png" />

## Features

- **Accounts & Assets**: Manage both your financial accounts (checking, savings, credit cards) and assets (property, valuables) in one place.
- **Transactions**: Record and categorize your transactions to keep track of your spending habits.
- **Budgeting**: Set monthly budgets for different categories and track your spending against them.
- **Financial Goals**: Set and track progress towards financial goals such as saving for a house or paying off debt.
- **Trends Charts**: Visualize spending trends with customizable charts that can be filtered by date range, account, and category.
- **CSV Import**: Import transactions in bulk using CSV files.
- **Sync Providers**: Integrate with financial institutions through providers like SimpleFIN and LunchFlow for automatic transaction and account balance syncing.
- **Auto-Categorization**: Train a machine learning model on your categorized transactions to automatically predict categories for new transactions.
- **Automatic Rules**: Create rules to automatically update transactions based on criteria like description, amount, or date.
- **Notifications**: Configure generic webhook, ntfy, and Discord destinations to receive notifications for selected Budget Board events.
- **Database Backups**: Superusers can schedule, create, and restore database backups from Settings.
- **User Authentication**: Choose between local username/password authentication, administrator-managed local accounts, or OIDC through an external identity provider.
- **Languages**: Selectable languages include English, German, French, and Simplified Chinese, with community-contributed translations. Dates and numbers are formatted for your language and locale.

## Getting Started

Follow the [quick start guide](https://budgetboard.net/docs/quick-start-guide) to set up Budget Board.

Before upgrading, check the [release notes](https://github.com/teelur/budget-board/releases) for any steps you need to take first. If you have a question about setup, ask it in [Q&A](https://github.com/teelur/budget-board/discussions/categories/q-a).

## Screenshots

<details>
<summary>More screenshots</summary>

<img width="45%" alt="Accounts" src="../img/budget-board-accounts.png" />
<img width="45%" alt="Assets" src="../img/budget-board-assets.png" />
<img width="45%" alt="Transactions" src="../img/budget-board-transactions.png" />
<img width="45%" alt="Budgets" src="../img/budget-board-budgets.png" />
<img width="45%" alt="Goals" src="../img/budget-board-goals.png" />
<img width="45%" alt="Trends" src="../img/budget-board-trends.png" />
<img width="45%" alt="External accounts" src="../img/budget-board-external-accounts.png" />

</details>

## Contributing

Report bugs in an [issue](https://github.com/teelur/budget-board/issues/new?template=bug_report.md) and suggest features in a [discussion](https://github.com/teelur/budget-board/discussions/categories/feature-requests). To help translate the app, visit [Weblate](https://hosted.weblate.org/engage/budget-board/). For code and documentation changes, see the [contributing guide](../CONTRIBUTING.md).

## License

Budget Board is licensed under the [GNU Affero General Public License v3.0](../LICENSE). The [AI disclosure](../AI-DISCLOSURE.md) describes how AI tools are used in this project.

<a href="https://trendshift.io/repositories/14793?utm_source=trendshift-badge&amp;utm_medium=badge&amp;utm_campaign=badge-trendshift-14793" target="_blank" rel="noopener noreferrer">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://trendshift.io/api/badge/trendshift/repositories/14793/daily?language=C%23&amp;theme=dark"/>
    <img src="https://trendshift.io/api/badge/trendshift/repositories/14793/daily?language=C%23" alt="teelur/budget-board | Trendshift" width="250" height="55"/>
  </picture>
</a>
