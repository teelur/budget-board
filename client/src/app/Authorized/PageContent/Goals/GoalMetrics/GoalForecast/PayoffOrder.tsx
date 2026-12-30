import { Group, Stack } from "@mantine/core";
import { BodyText } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { SignDisplay } from "~/helpers/currency";
import { useSensitiveAmountFormatter } from "~/hooks/useSensitiveAmountFormatter";
import { IGoalPayoffDebtResponse } from "~/models/goal";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";

interface PayoffOrderProps {
  debts: IGoalPayoffDebtResponse[];
}

const PayoffOrder = (props: PayoffOrderProps): React.ReactNode => {
  const { t } = useTranslation();
  const { dayjs, intlLocale } = useLocale();
  const formatAmount = useSensitiveAmountFormatter();

  const format = (amount: number): string =>
    formatAmount(amount, SignDisplay.Auto, undefined, 0);
  const percent = new Intl.NumberFormat(intlLocale, {
    style: "percent",
    maximumFractionDigits: 2,
  });

  return (
    <Stack gap="0.25rem">
      {props.debts.map((debt, index) => (
        <Group key={debt.accountID} gap="0.5rem" wrap="nowrap">
          <BodyText tone="secondary" size="sm">
            {index + 1}
          </BodyText>
          <Stack gap={0} flex="1 1 auto">
            <BodyText tone="primary" size="sm">
              {debt.name}
            </BodyText>
            <BodyText tone="secondary" size="xs">
              {t("payoff_debt_details", {
                balance: format(debt.balance),
                rate: percent.format(debt.interestRate),
              })}
              {debt.usualPayment !== null &&
                ` · ${t("payoff_debt_usual", { amount: format(debt.usualPayment) })}`}
            </BodyText>
          </Stack>
          {debt.payoffDate && (
            <BodyText tone="primary" size="sm">
              {dayjs(debt.payoffDate).format("MMM YYYY")}
            </BodyText>
          )}
        </Group>
      ))}
    </Stack>
  );
};

export default PayoffOrder;
