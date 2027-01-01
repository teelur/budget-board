import classes from "./BudgetsContent.module.css";

import { Group, Stack } from "@mantine/core";
import { HeadingText, Skeleton } from "@teelur/budget-board-ui";
import { IBudget } from "~/models/budget";
import { buildCategoriesTree, getParentCategory } from "~/helpers/category";
import { CategoryTypes } from "~/models/category";
import { ITransaction } from "~/models/transaction";
import {
  buildCategoryToDirectTransactionsTotalMap,
  buildCategoryToTransactionsTotalMap,
} from "~/helpers/transactions";
import BudgetActivityCard from "./BudgetActivityCard/BudgetActivityCard";
import BudgetPlanCard from "./BudgetPlanCard/BudgetPlanCard";
import BudgetsGroup from "./BudgetsGroup/BudgetsGroup";
import UnbudgetedGroup from "./UnbudgetedGroup/UnbudgetedGroup";
import { areStringsEqual } from "~/helpers/utils";
import FixParentBudgetButton from "./FixParentBudgetButton/FixParentBudgetButton";
import BudgetDetails from "./BudgetDetails/BudgetDetails";
import React from "react";
import { useDisclosure } from "@mantine/hooks";
import { useTranslation } from "react-i18next";
import { useTransactionCategories } from "~/providers/TransactionCategoryProvider/TransactionCategoryProvider";
import { buildCategoryToRecurringForecastTotalMap } from "~/helpers/recurringRules";
import { useRecurringForecastQuery } from "~/hooks/queries/useRecurringForecastQuery";
import { useRecurringForecastQueries } from "~/hooks/queries/useRecurringForecastQueries";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";

interface BudgetsContentProps {
  budgets: IBudget[];
  transactions: ITransaction[];
  selectedDates: Date[];
  selectedDate: Date | null;
  isPending?: boolean;
  isTransactionsPending?: boolean;
}

const BudgetsContent = (props: BudgetsContentProps) => {
  const [opened, { open, close }] = useDisclosure(false);
  const [selectedCategory, setSelectedCategory] = React.useState<string | null>(
    null,
  );
  const [selectedMonths, setSelectedMonths] = React.useState<Date[]>([]);
  const [selectedDirectParentOnly, setSelectedDirectParentOnly] =
    React.useState(false);

  const { t } = useTranslation();
  const { dayjs } = useLocale();
  const { allTransactionCategories, getCategoryType } =
    useTransactionCategories();
  const recurringForecastQuery = useRecurringForecastQuery({
    month: props.selectedDate,
    enabled: props.selectedDate !== null,
  });
  const recurringForecastQueries = useRecurringForecastQueries({
    months: props.selectedDates,
    enabled: props.selectedDates.length > 0,
  });

  const categoryToTransactionsTotalMap: Map<string, number> =
    buildCategoryToTransactionsTotalMap(props.transactions);
  const categoryToDirectTransactionsTotalMap =
    buildCategoryToDirectTransactionsTotalMap(props.transactions);
  const categoryToRecurringForecastTotalMap =
    buildCategoryToRecurringForecastTotalMap(recurringForecastQuery.data ?? []);

  const categoryTree = buildCategoriesTree(allTransactionCategories);

  const summaryTransactions = props.transactions.filter((transaction) =>
    dayjs(transaction.date).isSameOrBefore(dayjs(), "day"),
  );
  const summaryCategoryToTransactionsTotalMap =
    buildCategoryToTransactionsTotalMap(summaryTransactions);
  // Includes unpaid payments that were due earlier.
  const summaryForecastOccurrences = recurringForecastQueries.data;
  const summaryCategoryToRecurringForecastTotalMap =
    buildCategoryToRecurringForecastTotalMap(summaryForecastOccurrences);

  const incomeBudgets = props.budgets.filter((budget) =>
    areStringsEqual(getCategoryType(budget.category), CategoryTypes.Income),
  );
  const incomeCategoryTree = categoryTree.filter(
    (category) =>
      areStringsEqual(category.categoryType, CategoryTypes.Income) &&
      props.budgets.some((budget) =>
        areStringsEqual(budget.category, category.value),
      ),
  );

  const expenseBudgets = props.budgets.filter((budget) =>
    areStringsEqual(getCategoryType(budget.category), CategoryTypes.Expense),
  );
  const expenseCategoryTree = categoryTree.filter(
    (category) =>
      areStringsEqual(category.categoryType, CategoryTypes.Expense) &&
      props.budgets.some((budget) =>
        areStringsEqual(budget.category, category.value),
      ),
  );

  const unbudgetedCategoryTree = categoryTree.filter(
    (category) =>
      !props.budgets.some((budget) =>
        areStringsEqual(
          getParentCategory(budget.category, allTransactionCategories),
          getParentCategory(category.value, allTransactionCategories),
        ),
      ) &&
      categoryToTransactionsTotalMap.has(category.value.toLocaleLowerCase()),
  );

  const unbudgetedIncomeCategoryTree = unbudgetedCategoryTree.filter((c) =>
    areStringsEqual(c.categoryType, CategoryTypes.Income),
  );
  const unbudgetedExpenseCategoryTree = unbudgetedCategoryTree.filter((c) =>
    areStringsEqual(c.categoryType, CategoryTypes.Expense),
  );

  const isBudgetedCategory = (category: string): boolean =>
    props.budgets.some((budget) =>
      areStringsEqual(
        getParentCategory(budget.category, allTransactionCategories),
        getParentCategory(category, allTransactionCategories),
      ),
    );

  const projectedUnbudgetedTransactionsTotal =
    summaryForecastOccurrences.reduce((total, occurrence) => {
      const category = occurrence.category ?? occurrence.subcategory ?? "";
      return isBudgetedCategory(category) ? total : total + occurrence.amount;
    }, 0);

  const openBudgetDetails = (
    category: string,
    month: Date | null,
    directParentOnly = false,
  ) => {
    open();
    setSelectedCategory(category);
    setSelectedMonths(month ? [month] : [...props.selectedDates]);
    setSelectedDirectParentOnly(directParentOnly);
  };

  return (
    <Group gap="0.5rem" align="flex-start">
      <BudgetDetails
        isOpen={opened}
        close={close}
        category={selectedCategory ?? null}
        months={selectedMonths}
        directParentOnly={selectedDirectParentOnly}
      />
      <Stack w={{ base: "100%", md: "70%" }}>
        <Stack gap="0.5rem">
          <HeadingText tone="heading" level={4}>
            {t("income")}
          </HeadingText>
          {props.isPending ? (
            <Skeleton h={65} />
          ) : (
            <BudgetsGroup
              budgets={incomeBudgets}
              categoryNodes={incomeCategoryTree}
              categoryToTransactionsTotalMap={categoryToTransactionsTotalMap}
              categoryToDirectTransactionsTotalMap={
                categoryToDirectTransactionsTotalMap
              }
              categoryToRecurringForecastTotalMap={
                categoryToRecurringForecastTotalMap
              }
              selectedDate={props.selectedDate}
              openDetails={openBudgetDetails}
            />
          )}
          {props.isPending ? (
            <Skeleton h={65} />
          ) : (
            <UnbudgetedGroup
              categoryTree={unbudgetedIncomeCategoryTree}
              categoryToTransactionsTotalMap={categoryToTransactionsTotalMap}
              categoryToDirectTransactionsTotalMap={
                categoryToDirectTransactionsTotalMap
              }
              selectedDate={props.selectedDate}
              openDetails={openBudgetDetails}
            />
          )}
        </Stack>
        <Stack gap="0.5rem">
          <HeadingText tone="heading" level={4}>
            {t("expenses")}
          </HeadingText>
          {props.isPending ? (
            <Skeleton h={65} />
          ) : (
            <BudgetsGroup
              budgets={expenseBudgets}
              categoryNodes={expenseCategoryTree}
              categoryToTransactionsTotalMap={categoryToTransactionsTotalMap}
              categoryToDirectTransactionsTotalMap={
                categoryToDirectTransactionsTotalMap
              }
              categoryToRecurringForecastTotalMap={
                categoryToRecurringForecastTotalMap
              }
              selectedDate={props.selectedDate}
              openDetails={openBudgetDetails}
            />
          )}
          {props.isPending ? (
            <Skeleton h={65} />
          ) : (
            <UnbudgetedGroup
              categoryTree={unbudgetedExpenseCategoryTree}
              categoryToTransactionsTotalMap={categoryToTransactionsTotalMap}
              categoryToDirectTransactionsTotalMap={
                categoryToDirectTransactionsTotalMap
              }
              selectedDate={props.selectedDate}
              openDetails={openBudgetDetails}
              showUncategorized
            />
          )}
        </Stack>
      </Stack>
      <Stack
        className={classes.summary}
        style={{ flexGrow: 1 }}
        w={{ base: "100%", md: "20%" }}
        h={{ base: "auto", md: "100%" }}
      >
        <BudgetActivityCard
          incomeCategories={incomeCategoryTree}
          expenseCategories={expenseCategoryTree}
          budgets={props.budgets}
          categoryToTransactionsTotalMap={summaryCategoryToTransactionsTotalMap}
          categoryToRecurringForecastTotalMap={
            summaryCategoryToRecurringForecastTotalMap
          }
          unbudgetedIncomeCategoryTree={unbudgetedIncomeCategoryTree}
          unbudgetedExpenseCategoryTree={unbudgetedExpenseCategoryTree}
          projectedUnbudgetedTransactionsTotal={
            projectedUnbudgetedTransactionsTotal
          }
          isPending={
            (props.isPending ?? false) ||
            (props.isTransactionsPending ?? false) ||
            recurringForecastQueries.isPending
          }
          isForecastError={recurringForecastQueries.isError}
        />
        <BudgetPlanCard
          incomeCategories={incomeCategoryTree}
          expenseCategories={expenseCategoryTree}
          budgets={props.budgets}
          isPending={props.isPending ?? false}
        />
        <FixParentBudgetButton
          budgets={props.budgets}
          categoryTree={categoryTree}
          categoryToTransactionsTotalMap={categoryToTransactionsTotalMap}
        />
      </Stack>
    </Group>
  );
};

export default BudgetsContent;
