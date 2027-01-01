import classes from "./EditableGoalCardContent.module.css";

import { Flex, Group, Stack } from "@mantine/core";
import {
  ActionIcon,
  Badge,
  Button,
  AmountText,
  Progress,
  NumberInput,
  TextInput,
  DateInput,
  BodyText,
  LoadingOverlay,
} from "@teelur/budget-board-ui";
import React from "react";
import { sumAccountsTotalBalance } from "~/helpers/accounts";
import { getCurrencySymbol, SignDisplay } from "~/helpers/currency";
import { IGoalResponse } from "~/models/goal";
import { NotificationType, showNotification } from "~/helpers/notifications";
import { PencilIcon } from "lucide-react";
import { useField } from "@mantine/form";
import { DateValue } from "@mantine/dates";
import {
  getGoalCurrentAmount,
  getGoalProjection,
  getGoalTargetAmount,
} from "~/helpers/goals";
import { StatusColorType } from "~/helpers/budgets";
import { Trans, useTranslation } from "react-i18next";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import { useCompleteGoalMutation } from "~/hooks/mutations/goals/useCompleteGoalMutation";
import { useUpdateGoalMutation } from "~/hooks/mutations/goals/useUpdateGoalMutation";
import AccountMultiSelect from "~/components/AccountMultiSelect/AccountMultiSelect";
import DeleteGoalButton from "../../DeleteGoalButton/DeleteGoalButton";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";
import { usePrivacyMode } from "~/providers/PrivacyModeProvider/PrivacyModeProvider";

interface GoalCardContentProps {
  goal: IGoalResponse;
  toggleIsSelected: () => void;
}

const EditableGoalCardContent = (
  props: GoalCardContentProps,
): React.ReactNode => {
  const { t } = useTranslation();
  const {
    dayjs,
    dayjsLocale,
    intlLocale,
    longDateFormat,
    thousandsSeparator,
    decimalSeparator,
  } = useLocale();
  const { preferredCurrency, decimalPlaces } = useUserSettings();
  const { isPrivacyModeEnabled } = usePrivacyMode();
  const updateGoalMutation = useUpdateGoalMutation();
  const completeGoalMutation = useCompleteGoalMutation();

  const { completeDate, monthlyPayment } = getGoalProjection(props.goal);

  const savedAccountIds = props.goal.accounts
    .filter((account) => account.deleted === null)
    .map((account) => account.id);
  // The selection is saved once, when the dropdown closes. Saving each change would build the next
  // one from a list that does not have the previous one yet.
  const [selectedAccountIds, setSelectedAccountIds] = React.useState<
    string[] | null
  >(null);
  const isAccountDropdownOpen = React.useRef(false);

  const saveAccounts = (accountIds: string[]) => {
    const isUnchanged =
      accountIds.length === savedAccountIds.length &&
      accountIds.every((id) => savedAccountIds.includes(id));
    if (isUnchanged) {
      setSelectedAccountIds(null);
      return;
    }

    updateGoalMutation.mutate(
      { id: props.goal.id, accountIds },
      { onSettled: () => setSelectedAccountIds(null) },
    );
  };

  const goalNameField = useField<string>({
    initialValue: props.goal.name,
  });
  const goalTargetAmountField = useField<number | string>({
    initialValue: props.goal.amount,
  });
  const goalMonthlyContributionField = useField<
    number | string,
    "uncontrolled"
  >({
    mode: "uncontrolled",
    initialValue: props.goal.monthlyContribution,
  });
  const goalTargetDateField = useField<DateValue>({
    initialValue: dayjs(props.goal.completeDate).isValid()
      ? props.goal.completeDate
      : null,
  });

  const getElementForMonthlyContribution = () => {
    // A goal with a forecast changes its contribution there.
    if (props.goal.isMonthlyContributionEditable && !props.goal.forecast) {
      return (
        <NumberInput
          key={goalMonthlyContributionField.key}
          size="xs"
          maw={100}
          min={0}
          prefix={getCurrencySymbol(preferredCurrency)}
          thousandSeparator={thousandsSeparator}
          decimalSeparator={decimalSeparator}
          decimalScale={decimalPlaces}
          wrapperProps={{ onClick: (e) => e.stopPropagation() }}
          {...goalMonthlyContributionField.getInputProps()}
          onBlur={() => {
            const monthlyContribution = Number(
              goalMonthlyContributionField.getValue(),
            );
            if (
              Number.isFinite(monthlyContribution) &&
              monthlyContribution > 0
            ) {
              updateGoalMutation.mutate({
                id: props.goal.id,
                monthlyContribution,
              });
            } else {
              showNotification({
                type: NotificationType.Error,
                message: t("invalid_monthly_contribution"),
              });
            }
          }}
        />
      );
    }

    return (
      <AmountText
        amount={monthlyPayment}
        size="md"
        disableStatusColor
        isSensitive={isPrivacyModeEnabled}
        locale={intlLocale}
        currency={preferredCurrency}
        decimalPlaces={0}
        key="total-not-edit"
      />
    );
  };

  const getElementForCompleteDate = () => {
    if (props.goal.isCompleteDateEditable) {
      return (
        <Flex
          onClick={(e) => {
            e.stopPropagation();
          }}
        >
          <DateInput
            className="h-8"
            {...goalTargetDateField.getInputProps()}
            locale={dayjsLocale}
            valueFormat={longDateFormat}
            onChange={(date) => {
              const parsedDate = dayjs(date);

              if (parsedDate.isValid()) {
                goalTargetDateField.setValue(parsedDate.toDate());
                updateGoalMutation.mutate({
                  id: props.goal.id,
                  completeDate: parsedDate.format("YYYY-MM-DD"),
                });
              } else {
                showNotification({
                  type: NotificationType.Error,
                  message: t("invalid_target_date"),
                });
              }
            }}
          />
        </Flex>
      );
    }

    return (
      <BodyText tone="primary" size="sm" key="date-not-edit">
        {completeDate ? dayjs(completeDate).format("MMMM YYYY") : "—"}
      </BodyText>
    );
  };

  const getElementForTargetAmount = () => {
    if (props.goal.amount !== 0) {
      return (
        <Flex
          onClick={(e) => {
            e.stopPropagation();
          }}
        >
          <NumberInput
            maw={100}
            min={0}
            prefix={getCurrencySymbol(preferredCurrency)}
            thousandSeparator={thousandsSeparator}
            decimalSeparator={decimalSeparator}
            decimalScale={decimalPlaces}
            {...goalTargetAmountField.getInputProps()}
            onBlur={() => {
              const targetAmount = Number(goalTargetAmountField.getValue());
              if (Number.isFinite(targetAmount) && targetAmount > 0) {
                updateGoalMutation.mutate({
                  id: props.goal.id,
                  amount: targetAmount,
                });
              } else {
                showNotification({
                  type: NotificationType.Error,
                  message: t("invalid_target_amount"),
                });
              }
            }}
          />
        </Flex>
      );
    }

    return (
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
      />
    );
  };

  return (
    <>
      <LoadingOverlay
        visible={updateGoalMutation.isPending || completeGoalMutation.isPending}
      />
      <Group style={{ containerType: "inline-size" }} wrap="nowrap">
        <Stack w="100%" gap="0.25rem">
          <Flex className={classes.header}>
            <Group align="center" gap={10}>
              <TextInput
                {...goalNameField.getInputProps()}
                onBlur={(event) => {
                  if (event.currentTarget.value.length > 0) {
                    goalNameField.setValue(event.currentTarget.value);
                    updateGoalMutation.mutate({
                      id: props.goal.id,
                      name: event.currentTarget.value,
                    });
                  } else {
                    showNotification({
                      type: NotificationType.Error,
                      message: t("invalid_goal_name"),
                    });
                  }
                }}
                onClick={(e) => e.stopPropagation()}
              />
              {!!props.goal.interestRate && (
                <Badge variant="light" color="primary" size="xs">
                  {t("interest_rate_apr", {
                    rate: new Intl.NumberFormat(intlLocale, {
                      style: "percent",
                      maximumFractionDigits: 2,
                    }).format(props.goal.interestRate),
                  })}
                </Badge>
              )}
              {/* This is an escape hatch in case the sync does not catch it */}
              {props.goal.percentComplete >= 100 && (
                <Button
                  variant="filled"
                  color="success"
                  size="sm"
                  onClick={(e) => {
                    e.stopPropagation();
                    completeGoalMutation.mutate(props.goal.id);
                  }}
                  loading={completeGoalMutation.isPending}
                >
                  {t("mark_as_complete")}
                </Button>
              )}
              <ActionIcon
                variant="outline"
                color="primary"
                size="compact-sm"
                onClick={(e) => {
                  e.stopPropagation();
                  props.toggleIsSelected();
                }}
              >
                <PencilIcon size={16} />
              </ActionIcon>
            </Group>
            <Flex justify="flex-end" align="center" gap="0.25rem">
              <Trans
                i18nKey="x_of_y"
                components={[
                  <AmountText
                    amount={getGoalCurrentAmount(
                      props.goal,
                      sumAccountsTotalBalance(props.goal.accounts),
                    )}
                    size="lg"
                    disableStatusColor
                    isSensitive={isPrivacyModeEnabled}
                    locale={intlLocale}
                    currency={preferredCurrency}
                    decimalPlaces={0}
                    key="amount"
                  />,
                  <BodyText size="sm" key="of" />,
                  getElementForTargetAmount(),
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
            <Group align="center" gap="sm">
              <Flex align="center" gap="0.25rem">
                <BodyText tone="secondary" size="sm">
                  {t("projected_colon")}
                </BodyText>
                {getElementForCompleteDate()}
              </Flex>
            </Group>
            <Flex justify="flex-end" align="center" gap="0.25rem">
              <Trans
                i18nKey="x_of_y_this_month"
                components={[
                  <AmountText
                    amount={props.goal.monthlyContributionProgress}
                    size="md"
                    total={monthlyPayment}
                    type={StatusColorType.Target}
                    isSensitive={isPrivacyModeEnabled}
                    locale={intlLocale}
                    currency={preferredCurrency}
                    decimalPlaces={decimalPlaces}
                    key="amount"
                  />,
                  <BodyText size="sm" key="of" />,
                  getElementForMonthlyContribution(),
                  <BodyText size="sm" key="this_month" />,
                ]}
              />
            </Flex>
          </Flex>
          {props.goal.category && (
            <Stack gap="0.25rem">
              <BodyText tone="secondary" size="xs">
                {t("goal_category_edit_description", {
                  category: props.goal.category,
                })}
              </BodyText>
              <AccountMultiSelect
                size="xs"
                label={t("goal_accounts_label")}
                description={
                  <BodyText tone="secondary" size="xs" span>
                    {t("goal_accounts_optional_description")}
                  </BodyText>
                }
                value={selectedAccountIds ?? savedAccountIds}
                onDropdownOpen={() => {
                  isAccountDropdownOpen.current = true;
                }}
                onDropdownClose={() => {
                  isAccountDropdownOpen.current = false;
                  if (selectedAccountIds !== null) {
                    saveAccounts(selectedAccountIds);
                  }
                }}
                onChange={(accountIds) => {
                  setSelectedAccountIds(accountIds);
                  // Removing an account or clearing them does not open the dropdown.
                  if (!isAccountDropdownOpen.current) {
                    saveAccounts(accountIds);
                  }
                }}
              />
            </Stack>
          )}
        </Stack>
        <Group style={{ alignSelf: "stretch" }}>
          <DeleteGoalButton goal={props.goal} h="100%" />
        </Group>
      </Group>
    </>
  );
};

export default EditableGoalCardContent;
