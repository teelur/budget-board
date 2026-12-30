import { Group, Stack } from "@mantine/core";
import { BodyText, Button } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router";
import { IGoalPayoffPlanResponse, PayoffPlanStatus } from "~/models/goal";

interface PayoffWarningsProps {
  plan: IGoalPayoffPlanResponse;
}

const PayoffWarnings = (props: PayoffWarningsProps): React.ReactNode => {
  const { t } = useTranslation();
  const navigate = useNavigate();

  const withoutRate = props.plan.debts
    .filter((debt) => debt.interestRate === 0)
    .map((debt) => debt.name);
  const isBelowUsual =
    props.plan.usualMonthlyPayment !== null &&
    props.plan.monthlyPayment < props.plan.usualMonthlyPayment;

  return (
    <Stack gap="0.25rem">
      {props.plan.status === PayoffPlanStatus.NeverPaidOff ? (
        <BodyText tone="primary" size="sm">
          {t("payoff_never")}
        </BodyText>
      ) : (
        isBelowUsual && (
          <BodyText tone="primary" size="sm">
            {t("payoff_below_usual")}
          </BodyText>
        )
      )}
      {props.plan.isRough && (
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

export default PayoffWarnings;
