import { Flex, Stack } from "@mantine/core";
import { Card, CardHeader, Skeleton } from "@teelur/budget-board-ui";
import { ClipboardListIcon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import BudgetSummaryItem from "../BudgetSummaryItem/BudgetSummaryItem";
import { StatusColorType } from "~/helpers/budgets";
import { areStringsEqual, roundAwayFromZero } from "~/helpers/utils";
import { IBudget } from "~/models/budget";
import { ICategory } from "~/models/category";

interface BudgetPlanCardProps {
  incomeCategories: ICategory[];
  expenseCategories: ICategory[];
  budgets: IBudget[];
  isPending: boolean;
}

const BudgetPlanCard = (props: BudgetPlanCardProps): React.ReactNode => {
  const { t } = useTranslation();

  // Rollover is money carried over, not part of the planned income or expenses.
  const getLimitTotal = (categories: ICategory[]): number =>
    props.budgets
      .filter((b) =>
        categories.some((c) => areStringsEqual(b.category, c.value)),
      )
      .reduce((acc, b) => acc + b.limit, 0);

  const incomeTotal = getLimitTotal(props.incomeCategories);
  const expenseTotal = getLimitTotal(props.expenseCategories);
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
