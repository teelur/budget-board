import { Flex, Stack } from "@mantine/core";
import { Card, CardHeader, Skeleton } from "@teelur/budget-board-ui";
import { ClipboardListIcon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import BudgetSummaryItem from "../BudgetSummaryItem/BudgetSummaryItem";
import { getPlannedTotal, StatusColorType } from "~/helpers/budgets";
import { roundAwayFromZero } from "~/helpers/utils";
import { IBudget } from "~/models/budget";
import { useTransactionCategories } from "~/providers/TransactionCategoryProvider/TransactionCategoryProvider";

interface BudgetPlanCardProps {
  incomeBudgets: IBudget[];
  expenseBudgets: IBudget[];
  isPending: boolean;
}

const BudgetPlanCard = (props: BudgetPlanCardProps): React.ReactNode => {
  const { t } = useTranslation();
  const { allTransactionCategories } = useTransactionCategories();

  // Rollover is money carried over, not part of the planned income or expenses.
  const incomeTotal = getPlannedTotal(
    props.incomeBudgets,
    allTransactionCategories,
  );
  const expenseTotal = getPlannedTotal(
    props.expenseBudgets,
    allTransactionCategories,
  );
  const leftToBudget = roundAwayFromZero(incomeTotal - expenseTotal);

  return (
    <Card>
      <CardHeader icon={<ClipboardListIcon />} title={t("budget_plan")} />
      {props.isPending ? (
        <Card.Section py="0.25rem" px="0.5rem">
          <Flex h="100%" w="100%">
            <Skeleton h={100} />
          </Flex>
        </Card.Section>
      ) : (
        <>
          <Card.Section py="0.25rem" px="0.5rem">
            <Stack gap="0.25rem">
              <BudgetSummaryItem
                label={t("income")}
                amount={incomeTotal}
                budgetValueType={StatusColorType.Total}
                disableStatusColor
                hideProgress
              />
              <BudgetSummaryItem
                label={t("expenses")}
                amount={expenseTotal}
                budgetValueType={StatusColorType.Total}
                disableStatusColor
                hideProgress
              />
            </Stack>
          </Card.Section>
          <Card.Section py="0.25rem" px="0.5rem">
            <BudgetSummaryItem
              label={t(leftToBudget < 0 ? "over_budgeted" : "left_to_budget")}
              amount={leftToBudget}
              budgetValueType={StatusColorType.Total}
              hideProgress
            />
          </Card.Section>
        </>
      )}
    </Card>
  );
};

export default BudgetPlanCard;
