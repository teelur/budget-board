import { Alert, Skeleton } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { Navigate } from "react-router";
import {
  buildAnnualRecapStats,
  isAnnualRecapAvailable,
} from "~/helpers/annualRecap";
import { useAccountsQuery } from "~/hooks/queries/useAccountsQuery";
import { useAssetsQuery } from "~/hooks/queries/useAssetsQuery";
import { useBalancesQuery } from "~/hooks/queries/useBalancesQuery";
import { useTransactionsQuery } from "~/hooks/queries/useTransactionsQuery";
import { useValuesQuery } from "~/hooks/queries/useValuesQuery";
import { useAccountTypes } from "~/providers/AccountTypeProvider/AccountTypeProvider";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import { useTransactionCategories } from "~/providers/TransactionCategoryProvider/TransactionCategoryProvider";
import AnnualRecapStory from "./AnnualRecapStory";

const AnnualRecapContent = (): React.ReactNode => {
  const { t } = useTranslation();
  const { dayjs } = useLocale();
  const {
    allTransactionCategories,
    isPending: categoriesPending,
    isError: categoriesError,
  } = useTransactionCategories();
  const {
    allAccountTypes,
    isPending: accountTypesPending,
    isError: accountTypesError,
  } = useAccountTypes();
  const today = React.useMemo(() => dayjs(), [dayjs]);
  const year = today.year();
  const monthCount = today.month() + 1;
  const asOfDate = today.format("YYYY-MM-DD");
  const previousYear = year - 1;
  const previousYearAsOfDate = today.subtract(1, "year").format("YYYY-MM-DD");
  const selectedDates = React.useMemo(
    () =>
      [previousYear, year].flatMap((selectedYear) =>
        Array.from({ length: monthCount }, (_, index) => ({
          month: index + 1,
          year: selectedYear,
        })),
      ),
    [monthCount, previousYear, year],
  );
  const transactionsQuery = useTransactionsQuery({ selectedDates });
  const accountsQuery = useAccountsQuery();
  const assetsQuery = useAssetsQuery();

  const visibleAccounts = React.useMemo(
    () =>
      (accountsQuery.data ?? []).filter(
        (account) => !account.hideAccount && account.deleted === null,
      ),
    [accountsQuery.data],
  );
  const visibleAssets = React.useMemo(
    () =>
      (assetsQuery.data ?? []).filter((asset) => !asset.hide && !asset.deleted),
    [assetsQuery.data],
  );
  const accountIds = React.useMemo(
    () => visibleAccounts.map((account) => account.id),
    [visibleAccounts],
  );
  const assetIds = React.useMemo(
    () => visibleAssets.map((asset) => asset.id),
    [visibleAssets],
  );
  const balancesQuery = useBalancesQuery({
    accountIds,
    enabled: accountsQuery.isSuccess,
  });
  const valuesQuery = useValuesQuery({
    assetIds,
    enabled: assetsQuery.isSuccess,
  });

  const isPending =
    transactionsQuery.isPending ||
    accountsQuery.isPending ||
    assetsQuery.isPending ||
    balancesQuery.isPending ||
    valuesQuery.isPending ||
    categoriesPending ||
    accountTypesPending;
  const isError =
    transactionsQuery.isError ||
    accountsQuery.isError ||
    assetsQuery.isError ||
    balancesQuery.isError ||
    valuesQuery.isError ||
    categoriesError ||
    accountTypesError;

  const stats = React.useMemo(
    () =>
      buildAnnualRecapStats({
        year,
        asOfDate,
        transactions: transactionsQuery.data,
        categories: allTransactionCategories,
        accounts: accountsQuery.data ?? [],
        accountTypes: allAccountTypes,
        balances: balancesQuery.data,
        assets: assetsQuery.data ?? [],
        values: valuesQuery.data,
      }),
    [
      accountsQuery.data,
      allAccountTypes,
      allTransactionCategories,
      asOfDate,
      assetsQuery.data,
      balancesQuery.data,
      transactionsQuery.data,
      valuesQuery.data,
      year,
    ],
  );
  const previousYearStats = React.useMemo(
    () =>
      buildAnnualRecapStats({
        year: previousYear,
        asOfDate: previousYearAsOfDate,
        transactions: transactionsQuery.data,
        categories: allTransactionCategories,
        accounts: accountsQuery.data ?? [],
        accountTypes: allAccountTypes,
        balances: balancesQuery.data,
        assets: assetsQuery.data ?? [],
        values: valuesQuery.data,
      }),
    [
      accountsQuery.data,
      allAccountTypes,
      allTransactionCategories,
      assetsQuery.data,
      balancesQuery.data,
      previousYear,
      previousYearAsOfDate,
      transactionsQuery.data,
      valuesQuery.data,
    ],
  );

  const hasData =
    stats.transactionCount > 0 ||
    stats.accountValues.netWorthAtEnd !== null ||
    stats.trackedAssets.trackedAssetCount > 0;

  if (isError) {
    return (
      <Alert color="error" variant="light">
        {t("annual_recap_load_error")}
      </Alert>
    );
  }

  if (isPending) {
    return <Skeleton h={360} />;
  }

  if (!hasData) {
    return (
      <Alert color="info" variant="light">
        {t("annual_recap_no_data")}
      </Alert>
    );
  }

  return (
    <AnnualRecapStory
      stats={stats}
      previousYearStats={previousYearStats}
      categories={allTransactionCategories}
    />
  );
};

const AnnualRecap = (): React.ReactNode =>
  isAnnualRecapAvailable(new Date()) ? (
    <AnnualRecapContent />
  ) : (
    <Navigate to="/trends/transaction-trends" replace />
  );

export default AnnualRecap;
