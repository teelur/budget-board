import { ScrollArea, Stack } from "@mantine/core";
import { Navigate, Route, Routes } from "react-router";
import { Suspense, lazy } from "react";
import LoadingScreen from "~/components/LoadingScreen/LoadingScreen";
import { getProjectEnvVariables } from "~/shared/projectEnvVariables";
import { useTranslation } from "react-i18next";
import { TriangleAlert } from "lucide-react";
import { Alert } from "@teelur/budget-board-ui";

const Dashboard = lazy(() => import("./Dashboard/Dashboard"));
const Accounts = lazy(() => import("./Accounts/Accounts"));
const Assets = lazy(() => import("./Assets/Assets"));
const Transactions = lazy(() => import("./Transactions/Transactions"));
const TransactionsSettings = lazy(
  () => import("./Transactions/TransactionsSettings/TransactionsSettings"),
);
const AccountsSettings = lazy(
  () => import("./Accounts/AccountsSettings/AccountsSettings"),
);
const AccountsSettingsDeleted = lazy(
  () => import("./Accounts/AccountsSettings/DeletedAccounts/DeletedAccounts"),
);
const AccountsSettingsAccountTypes = lazy(
  () => import("./Accounts/AccountsSettings/AccountTypes/AccountTypes"),
);
const AssetsSettings = lazy(
  () => import("./Assets/AssetsSettings/AssetsSettings"),
);
const AssetsSettingsDeleted = lazy(
  () => import("./Assets/AssetsSettings/DeletedAssets/DeletedAssets"),
);
const AssetsSettingsAssetTypes = lazy(
  () => import("./Assets/AssetsSettings/AssetTypes/AssetTypes"),
);
const TransactionsSettingsCategories = lazy(
  () => import("./Transactions/TransactionsSettings/Categories/Categories"),
);
const TransactionsSettingsRules = lazy(
  () =>
    import("./Transactions/TransactionsSettings/AutomaticRules/AutomaticRules"),
);
const RecurringTransactions = lazy(
  () => import("./Transactions/RecurringTransactions/RecurringTransactions"),
);
const TransactionsSettingsDeleted = lazy(
  () =>
    import("./Transactions/TransactionsSettings/DeletedTransactions/DeletedTransactions"),
);
const TransactionsSettingsAutoCategorizer = lazy(
  () =>
    import("./Transactions/TransactionsSettings/AutoCategorizer/AutoCategorizer"),
);
const Budgets = lazy(() => import("./Budgets/Budgets"));
const BudgetsSettings = lazy(
  () => import("./Budgets/BudgetsSettings/BudgetsSettings"),
);
const Goals = lazy(() => import("./Goals/Goals"));
const GoalMetrics = lazy(() => import("./Goals/GoalMetrics/GoalMetrics"));
const Trends = lazy(() => import("./Trends/Trends"));
const TrendsTransactions = lazy(
  () => import("./Trends/TransactionTrendsTab/TransactionTrendsTab"),
);
const TrendsSpendingCategories = lazy(
  () => import("./Trends/SpendingCategoriesTab/SpendingCategoriesTab"),
);
const TrendsNetCashFlow = lazy(
  () => import("./Trends/NetCashFlowTab/NetCashFlowTab"),
);
const TrendsFlows = lazy(() => import("./Trends/FlowsTab/FlowsTab"));
const TrendsAssets = lazy(() => import("./Trends/AssetsTab/AssetsTab"));
const TrendsLiabilities = lazy(
  () => import("./Trends/LiabilitiesTab/LiabilitiesTab"),
);
const TrendsNetWorth = lazy(() => import("./Trends/NetWorthTab/NetWorthTab"));
const TrendsValues = lazy(() => import("./Trends/ValuesTab"));
const ExternalAccounts = lazy(
  () => import("./ExternalAccounts/ExternalAccounts"),
);
const Settings = lazy(() => import("./Settings/Settings"));
const SettingsUser = lazy(() => import("./Settings/SettingsUser/SettingsUser"));
const SettingsNotifications = lazy(
  () => import("./Settings/SettingsNotifications/SettingsNotifications"),
);
const SettingsSecurity = lazy(
  () => import("./Settings/SettingsSecurity/SettingsSecurity"),
);
const SettingsAdvanced = lazy(
  () => import("./Settings/AdvancedSettings/AdvancedSettings"),
);
const ManagedUsers = lazy(() => import("./Settings/ManagedUsers/ManagedUsers"));
const AdminAuditHistory = lazy(
  () => import("./Settings/AdminAuditHistory/AdminAuditHistory"),
);
const DatabaseBackups = lazy(
  () => import("./Settings/DatabaseBackups/DatabaseBackups"),
);

const PageContent = (): React.ReactNode => {
  const { t } = useTranslation();
  const { envVariables } = getProjectEnvVariables();
  const isDemoMode = envVariables.VITE_DEMO_MODE?.toLowerCase() === "true";

  const suspenseFallback = <LoadingScreen message={t("loading_page")} />;

  return (
    <ScrollArea
      w="100%"
      h="100%"
      type="auto"
      pb="0.3rem"
      offsetScrollbars="present"
    >
      <Stack w="100%" p="0.5rem" pb="var(--bulk-bar-height, 0)" align="center">
        {isDemoMode && (
          <Alert
            variant="filled"
            color="warning"
            icon={<TriangleAlert size={16} />}
            w="100%"
          >
            {t("demo_mode_banner")}
          </Alert>
        )}
        <Suspense fallback={suspenseFallback}>
          <Routes>
            <Route path="/dashboard" element={<Dashboard />} />
            <Route path="/accounts">
              <Route index element={<Accounts />} />
              <Route path="settings" element={<AccountsSettings />}>
                <Route
                  index
                  element={<Navigate to="account-types" replace />}
                />
                <Route
                  path="account-types"
                  element={<AccountsSettingsAccountTypes />}
                />
                <Route path="deleted" element={<AccountsSettingsDeleted />} />
              </Route>
            </Route>
            <Route path="/assets">
              <Route index element={<Assets />} />
              <Route path="settings" element={<AssetsSettings />}>
                <Route index element={<Navigate to="asset-types" replace />} />
                <Route
                  path="asset-types"
                  element={<AssetsSettingsAssetTypes />}
                />
                <Route path="deleted" element={<AssetsSettingsDeleted />} />
              </Route>
            </Route>
            <Route path="/transactions">
              <Route index element={<Transactions />} />
              <Route path="recurring" element={<RecurringTransactions />} />
              <Route path="settings" element={<TransactionsSettings />}>
                <Route index element={<Navigate to="categories" replace />} />
                <Route
                  path="categories"
                  element={<TransactionsSettingsCategories />}
                />
                <Route path="rules" element={<TransactionsSettingsRules />} />
                {/* Recurring transactions moved to their own page in v4 */}
                <Route
                  path="recurring"
                  element={<Navigate to="/transactions/recurring" replace />}
                />
                <Route
                  path="deleted"
                  element={<TransactionsSettingsDeleted />}
                />
                <Route
                  path="auto-categorizer"
                  element={<TransactionsSettingsAutoCategorizer />}
                />
              </Route>
            </Route>
            <Route path="/budgets">
              <Route index element={<Budgets />} />
              <Route path="settings" element={<BudgetsSettings />} />
            </Route>
            <Route path="/goals">
              <Route index element={<Goals />} />
              <Route path=":goalId" element={<GoalMetrics />} />
            </Route>
            <Route path="/trends" element={<Trends />}>
              <Route
                index
                element={<Navigate to="transaction-trends" replace />}
              />
              <Route
                path="transaction-trends"
                element={<TrendsTransactions />}
              />
              {/* Spending was updated to Transaction Trends in v3.9 */}
              <Route
                path="spending"
                element={<Navigate to="../transaction-trends" replace />}
              />
              <Route
                path="spending-categories"
                element={<TrendsSpendingCategories />}
              />
              <Route path="net-cash-flow" element={<TrendsNetCashFlow />} />
              <Route path="flows" element={<TrendsFlows />} />
              <Route path="assets" element={<TrendsAssets />} />
              <Route path="liabilities" element={<TrendsLiabilities />} />
              <Route path="net-worth" element={<TrendsNetWorth />} />
              <Route path="values" element={<TrendsValues />} />
            </Route>
            <Route path="/external-accounts" element={<ExternalAccounts />} />
            <Route path="/settings" element={<Settings />}>
              <Route index element={<Navigate to="user" replace />} />
              <Route path="user" element={<SettingsUser />} />
              <Route path="notifications" element={<SettingsNotifications />} />
              <Route path="security" element={<SettingsSecurity />} />
              <Route path="advanced" element={<SettingsAdvanced />} />
              <Route path="user-management" element={<ManagedUsers />} />
              <Route path="admin-history" element={<AdminAuditHistory />} />
              <Route path="database-backups" element={<DatabaseBackups />} />
            </Route>
          </Routes>
        </Suspense>
      </Stack>
    </ScrollArea>
  );
};

export default PageContent;
