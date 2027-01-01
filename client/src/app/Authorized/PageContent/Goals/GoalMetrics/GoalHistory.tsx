import { Group } from "@mantine/core";
import { DatesRangeValue } from "@mantine/dates";
import { BodyText, Button } from "@teelur/budget-board-ui";
import { LineChartIcon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import ValueChart from "~/components/Charts/ValueChart/ValueChart";
import { useBalancesQuery } from "~/hooks/queries/useBalancesQuery";
import { IBalanceResponse } from "~/models/balance";
import { IGoalResponse } from "~/models/goal";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import GoalMetricCard from "./GoalMetricCard";

interface GoalHistoryProps {
  goal: IGoalResponse;
}

const GoalHistory = (props: GoalHistoryProps): React.ReactNode => {
  const { t } = useTranslation();
  const { dayjs } = useLocale();
  const balancesQuery = useBalancesQuery({
    accountIds: props.goal.accounts.map((account) => account.id),
  });

  const [lookbackMonths, setLookbackMonths] = React.useState(3);

  const dateRange: DatesRangeValue<string> = [
    dayjs().subtract(lookbackMonths, "month").toISOString(),
    dayjs().toISOString(),
  ];

  return (
    <GoalMetricCard
      title={t("goal_trends")}
      icon={LineChartIcon}
      actions={
        <Group gap="0.5rem">
          {[3, 6, 12].map((months) => (
            <Button
              key={months}
              variant="filled"
              color="primary"
              size="compact-xs"
              selected={lookbackMonths === months}
              onClick={() => setLookbackMonths(months)}
            >
              {t(`${months}_months`)}
            </Button>
          ))}
        </Group>
      }
    >
      {props.goal.category && (
        <BodyText tone="secondary" size="sm">
          {t("goal_trends_account_balance_message")}
        </BodyText>
      )}
      <ValueChart
        items={props.goal.accounts}
        values={
          balancesQuery.data?.map((balance: IBalanceResponse) => ({
            ...balance,
            parentId: balance.accountID || "",
          })) ?? []
        }
        dateRange={dateRange}
        invertYAxis={props.goal.amount === 0}
      />
    </GoalMetricCard>
  );
};

export default GoalHistory;
