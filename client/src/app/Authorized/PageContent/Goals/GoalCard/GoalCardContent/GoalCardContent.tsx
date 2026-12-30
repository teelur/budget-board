import classes from "./GoalCardContent.module.css";

import { Flex, Group, Stack } from "@mantine/core";
import {
  ActionIcon,
  Badge,
  AmountText,
  Progress,
  BodyText,
} from "@teelur/budget-board-ui";
import React from "react";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";
import { sumAccountsTotalBalance } from "~/helpers/accounts";
import { SignDisplay } from "~/helpers/currency";
import { getGoalTargetAmount } from "~/helpers/goals";
import { IGoalResponse } from "~/models/goal";
import { PencilIcon } from "lucide-react";
import { useSensitiveAmountFormatter } from "~/hooks/useSensitiveAmountFormatter";
import { StatusColorType } from "~/helpers/budgets";
import { Trans, useTranslation } from "react-i18next";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import { usePrivacyMode } from "~/providers/PrivacyModeProvider/PrivacyModeProvider";

interface GoalCardContentProps {
  goal: IGoalResponse;
  includeInterest: boolean;
  toggleIsSelected?: () => void;
}

const GoalCardContent = (props: GoalCardContentProps): React.ReactNode => {
  const { t } = useTranslation();
  const { dayjs, intlLocale } = useLocale();
  const { preferredCurrency } = useUserSettings();
  const { isPrivacyModeEnabled } = usePrivacyMode();
  const formatAmount = useSensitiveAmountFormatter();
  const formatSensitiveAmount = (amount: number): string =>
    formatAmount(amount, SignDisplay.Auto, undefined, 0);

  // A forecast is more accurate than the goal's own estimates, so prefer it.
  const plan = props.goal.payoffPlan;
  const projectedDate = props.goal.isCompleteDateEditable
    ? props.goal.completeDate
    : plan
      ? plan.payoffDate
      : props.goal.completeDate;
  const monthlyPayment = props.goal.isMonthlyContributionEditable
    ? props.goal.monthlyContribution
    : (plan?.monthlyPayment ?? props.goal.monthlyContribution);

  return (
    <Group style={{ containerType: "inline-size" }} wrap="nowrap">
      <Stack w="100%" gap="0.1rem">
        <Flex className={classes.header}>
          <Group align="center" gap={10} wrap="nowrap">
            <BodyText tone="primary" size="lg" fw={500}>
              {props.goal.name}
            </BodyText>
            {props.includeInterest && props.goal.interestRate && (
              <Badge variant="light" color="primary" size="xs">
                {t("interest_rate_apr", {
                  rate: new Intl.NumberFormat(intlLocale, {
                    style: "percent",
                    maximumFractionDigits: 2,
                  }).format(props.goal.interestRate),
                })}
              </Badge>
            )}
            {props.toggleIsSelected && (
              <ActionIcon
                variant="ghost"
                color="primary"
                size="compact-xs"
                onClick={(e) => {
                  e.stopPropagation();
                  props.toggleIsSelected?.();
                }}
              >
                <PencilIcon size={16} />
              </ActionIcon>
            )}
          </Group>
          <Flex justify="flex-end" align="center" gap="0.25rem">
            <Trans
              i18nKey="x_of_y"
              components={[
                <AmountText
                  amount={
                    sumAccountsTotalBalance(props.goal.accounts) -
                    props.goal.initialAmount
                  }
                  disableStatusColor
                  size="lg"
                  isSensitive={isPrivacyModeEnabled}
                  locale={intlLocale}
                  currency={preferredCurrency}
                  decimalPlaces={0}
                  signDisplay={SignDisplay.Auto}
                  invertSign={false}
                  key="amount"
                />,
                <BodyText tone="secondary" size="md" key="of" />,
                <AmountText
                  amount={getGoalTargetAmount(
                    props.goal.amount,
                    props.goal.initialAmount,
                  )}
                  disableStatusColor
                  size="lg"
                  isSensitive={isPrivacyModeEnabled}
                  locale={intlLocale}
                  currency={preferredCurrency}
                  decimalPlaces={0}
                  signDisplay={SignDisplay.Auto}
                  invertSign={false}
                  key="total"
                />,
              ]}
            />
          </Flex>
        </Flex>
        <Progress
          value={props.goal.percentComplete}
          size="md"
          label
          ariaLabel={props.goal.name}
        />
        <Flex className={classes.footer}>
          <Group align="center" gap="0.25rem">
            <BodyText tone="secondary" size="sm" key="label">
              {t("projected_colon")}
            </BodyText>
            <BodyText tone="primary" size="sm" key="date-not-edit">
              {projectedDate ? dayjs(projectedDate).format("MMMM YYYY") : "—"}
            </BodyText>
          </Group>
          <Flex justify="flex-end" align="center" gap="0.25rem">
            <Trans
              i18nKey="x_of_y_this_month"
              values={{
                total: formatSensitiveAmount(monthlyPayment),
              }}
              components={[
                <AmountText
                  amount={props.goal.monthlyContributionProgress}
                  size="md"
                  total={monthlyPayment}
                  type={StatusColorType.Target}
                  isSensitive={isPrivacyModeEnabled}
                  locale={intlLocale}
                  currency={preferredCurrency}
                  decimalPlaces={0}
                  key="amount"
                />,
                <BodyText tone="secondary" size="sm" key="of" />,
                <AmountText
                  amount={monthlyPayment}
                  size="md"
                  disableStatusColor
                  isSensitive={isPrivacyModeEnabled}
                  locale={intlLocale}
                  currency={preferredCurrency}
                  decimalPlaces={0}
                  key="total-not-edit"
                />,
              ]}
            />
          </Flex>
        </Flex>
      </Stack>
    </Group>
  );
};

export default GoalCardContent;
