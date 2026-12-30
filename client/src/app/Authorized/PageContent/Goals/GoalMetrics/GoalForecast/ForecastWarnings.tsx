import { Group, Stack } from "@mantine/core";
import { BodyText, Button } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router";
import { ForecastStatus, IGoalForecastResponse } from "~/models/goal";

interface ForecastWarningsProps {
  isDebt: boolean;
  forecast: IGoalForecastResponse;
}

const ForecastWarnings = (props: ForecastWarningsProps): React.ReactNode => {
  const { t } = useTranslation();
  const navigate = useNavigate();

  const withoutRate = props.forecast.debts
    .filter((debt) => debt.interestRate === 0)
    .map((debt) => debt.name);
  // Saving less than usual needs no warning; underpaying a lender does.
  const isBelowUsual =
    props.isDebt &&
    props.forecast.usualMonthlyContribution !== null &&
    props.forecast.monthlyContribution <
      props.forecast.usualMonthlyContribution;

  return (
    <Stack gap="0.25rem">
      {props.forecast.status === ForecastStatus.NeverReached ? (
        <BodyText tone="primary" size="sm">
          {props.isDebt ? t("payoff_never") : t("savings_never")}
        </BodyText>
      ) : (
        isBelowUsual && (
          <BodyText tone="primary" size="sm">
            {t("payoff_below_usual")}
          </BodyText>
        )
      )}
      {props.forecast.isRough && (
        <BodyText tone="secondary" size="sm">
          {t("payoff_rough_note")}
        </BodyText>
      )}
      {withoutRate.length > 0 && (
        <Group gap="0.5rem">
          <BodyText tone="secondary" size="sm">
            {t("payoff_missing_rate", { names: withoutRate.join(", ") })}
          </BodyText>
          <Button
            variant="filled"
            color="secondary"
            size="compact-xs"
            onClick={(e) => {
              e.stopPropagation();
              navigate("/accounts");
            }}
          >
            {t("add_rate")}
          </Button>
        </Group>
      )}
    </Stack>
  );
};

export default ForecastWarnings;
