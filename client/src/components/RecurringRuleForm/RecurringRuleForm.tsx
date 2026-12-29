import { Collapse, Group, Stack } from "@mantine/core";
import {
  Button,
  CategorySelect,
  Checkbox,
  DateInput,
  NumberInput,
  SegmentedControl,
  Select,
  TextInput,
} from "@teelur/budget-board-ui";
import { useForm } from "@mantine/form";
import { ChevronDownIcon, ChevronUpIcon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import { ModalActions } from "~/components/ModalActions/ModalActions";
import { getIsParentCategory, getParentCategory } from "~/helpers/category";
import { getCurrencySymbol } from "~/helpers/currency";
import {
  getNextRecurringDate,
  getRecurringRuleSuggestion,
  getStartDateForNextDate,
} from "~/helpers/recurringRuleForm";
import {
  getRecurringCadenceIntervalMaximum,
  getUpcomingRecurringDates,
} from "~/helpers/recurringRules";
import { useCreateRecurringRuleMutation } from "~/hooks/mutations/recurringRules/useCreateRecurringRuleMutation";
import { useUpdateRecurringRuleMutation } from "~/hooks/mutations/recurringRules/useUpdateRecurringRuleMutation";
import { useAccountsQuery } from "~/hooks/queries/useAccountsQuery";
import {
  defaultRecurringCadence,
  IRecurringCadence,
  IRecurringRulePreviewRequest,
  IRecurringRuleResponse,
  RecurringAmountMode,
  RecurringAmountModes,
  RecurringCadenceModes,
} from "~/models/recurringRule";
import { ITransaction } from "~/models/transaction";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import { useTransactionCategories } from "~/providers/TransactionCategoryProvider/TransactionCategoryProvider";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";
import RecurringRulePreview from "./RecurringRulePreview/RecurringRulePreview";
import RecurringScheduleFields from "./RecurringScheduleFields/RecurringScheduleFields";

const DATE_FORMAT = "YYYY-MM-DD";
const MAXIMUM_GRACE_PERIOD_DAYS = 60;

interface RecurringRuleFormProps {
  rule?: IRecurringRuleResponse;
  /** Transactions to create the rule from. */
  transactions?: ITransaction[];
  onSuccess: () => void;
  onCancel?: () => void;
}

interface RecurringRuleFormValues {
  accountID: string;
  merchantName: string;
  category: string;
  cadence: IRecurringCadence;
  /** The next date is derived from this, so editing a rule never moves its schedule by itself. */
  startDate: string | null;
  endDate: string | null;
  amountMode: RecurringAmountMode;
  amount: number | string;
  gracePeriodDays: number | string;
  isActive: boolean;
}

const RecurringRuleForm = (props: RecurringRuleFormProps): React.ReactNode => {
  const { t } = useTranslation();
  const {
    dayjs,
    dayjsLocale,
    longDateFormat,
    thousandsSeparator,
    decimalSeparator,
  } = useLocale();
  const { preferredCurrency, decimalPlaces } = useUserSettings();
  const { allTransactionCategories } = useTransactionCategories();
  const accountsQuery = useAccountsQuery();
  const createMutation = useCreateRecurringRuleMutation();
  const updateMutation = useUpdateRecurringRuleMutation();
  const today = dayjs().format(DATE_FORMAT);

  const getInitialValues = (): RecurringRuleFormValues => {
    if (props.rule) {
      return {
        accountID: props.rule.accountID,
        merchantName: props.rule.merchantName ?? "",
        category: props.rule.subcategory || props.rule.category || "",
        cadence: props.rule.cadence,
        startDate: props.rule.startDate,
        endDate: props.rule.endDate,
        amountMode: props.rule.amountMode,
        amount: props.rule.amount,
        gracePeriodDays: props.rule.gracePeriodDays ?? "",
        isActive: props.rule.isActive,
      };
    }

    return {
      accountID: "",
      merchantName: "",
      category: "",
      cadence: defaultRecurringCadence,
      startDate: today,
      amountMode: RecurringAmountModes.Fixed,
      amount: "",
      gracePeriodDays: "",
      ...getRecurringRuleSuggestion(props.transactions ?? []),
      endDate: null,
      isActive: true,
    };
  };

  const form = useForm<RecurringRuleFormValues>({
    initialValues: getInitialValues(),
    validateInputOnBlur: ["amount", "gracePeriodDays"],
    validate: {
      accountID: (value) => (value ? null : t("account_is_required")),
      cadence: (value) => {
        if (!Number.isInteger(value.interval) || value.interval <= 0) {
          return t("recurring_interval_required");
        }
        const maximum = getRecurringCadenceIntervalMaximum(
          value.unit,
          value.mode ?? RecurringCadenceModes.Interval,
        );
        return maximum !== undefined && value.interval > maximum
          ? t("recurring_cadence_maximum", { maximum })
          : null;
      },
      startDate: (value) => (value ? null : t("date_is_required")),
      endDate: (value, values) =>
        value && values.startDate && value < values.startDate
          ? t("recurring_end_date_before_start")
          : null,
      amount: (value) =>
        value !== "" && Number(value) !== 0
          ? null
          : t("recurring_amount_required"),
      gracePeriodDays: (value) =>
        value === "" ||
        (Number.isInteger(Number(value)) &&
          Number(value) >= 0 &&
          Number(value) <= MAXIMUM_GRACE_PERIOD_DAYS)
          ? null
          : t("recurring_grace_period_invalid", {
              maximum: MAXIMUM_GRACE_PERIOD_DAYS,
            }),
    },
  });
  const [areMoreOptionsShown, setAreMoreOptionsShown] = React.useState(
    // The account is required, so show it unless it is already known.
    form.values.accountID === "",
  );
  const moreOptionsID = React.useId();

  const { cadence, startDate, endDate, category } = form.values;
  const isCadenceValid = form.isValid("cadence");

  const getRule = (): IRecurringRulePreviewRequest | null => {
    if (!form.isValid() || !startDate) {
      return null;
    }

    return {
      id: props.rule?.id ?? null,
      transactionIDs: props.transactions?.map((transaction) => transaction.id),
      accountID: form.values.accountID,
      merchantName: form.values.merchantName || null,
      category: category
        ? getParentCategory(category, allTransactionCategories)
        : null,
      subcategory:
        category && !getIsParentCategory(category, allTransactionCategories)
          ? category
          : null,
      cadence,
      startDate,
      endDate,
      isActive: form.values.isActive,
      amountMode: form.values.amountMode,
      amount: Number(form.values.amount),
      gracePeriodDays:
        form.values.gracePeriodDays === ""
          ? null
          : Number(form.values.gracePeriodDays),
    };
  };
  const rule = getRule();

  const submit = () => {
    const { errors } = form.validate();
    if (
      errors.accountID ||
      errors.startDate ||
      errors.endDate ||
      errors.gracePeriodDays
    ) {
      setAreMoreOptionsShown(true);
    }
    if (!rule) {
      return;
    }

    const { id, ...data } = rule;
    if (id) {
      updateMutation.mutate({ ...data, id }, { onSuccess: props.onSuccess });
      return;
    }
    createMutation.mutate({ data }, { onSuccess: props.onSuccess });
  };

  const nextDate =
    startDate && isCadenceValid
      ? getNextRecurringDate(cadence, startDate, endDate, today)
      : null;
  const hasEnded = endDate !== null && endDate < today;
  const accountOptions = (accountsQuery.data ?? [])
    .filter((account) => account.deleted === null)
    .sort((first, second) => first.name.localeCompare(second.name))
    .map((account) => ({ value: account.id, label: account.name }));

  return (
    <Stack gap="0.5rem">
      <TextInput
        label={t("merchant_name")}
        placeholder={t("enter_merchant_name")}
        {...form.getInputProps("merchantName")}
      />
      <NumberInput
        label={t("amount")}
        description={t(
          form.values.amountMode === RecurringAmountModes.Automatic
            ? "recurring_amount_description"
            : "recurring_amount_sign_description",
        )}
        placeholder={t("enter_amount")}
        prefix={getCurrencySymbol(preferredCurrency)}
        decimalScale={decimalPlaces}
        thousandSeparator={thousandsSeparator}
        decimalSeparator={decimalSeparator}
        {...form.getInputProps("amount")}
      />
      <SegmentedControl
        color="secondary"
        size="sm"
        fullWidth
        aria-label={t("recurring_amount_mode")}
        data={[
          { value: RecurringAmountModes.Fixed, label: t("fixed_amount") },
          {
            value: RecurringAmountModes.Automatic,
            label: t("automatic_amount"),
          },
        ]}
        value={form.values.amountMode}
        onChange={(value) =>
          form.setFieldValue("amountMode", value as RecurringAmountMode)
        }
      />
      <RecurringScheduleFields
        cadence={cadence}
        onChange={(value) => form.setFieldValue("cadence", value)}
        error={form.errors.cadence}
      />
      <DateInput
        label={t("recurring_next_date")}
        placeholder={t(hasEnded ? "recurring_rule_ended" : "select_a_date")}
        value={nextDate}
        minDate={today}
        maxDate={endDate ?? undefined}
        disabled={!isCadenceValid || hasEnded}
        locale={dayjsLocale}
        valueFormat={longDateFormat}
        onChange={(value) => {
          if (value && value !== nextDate) {
            form.setFieldValue(
              "startDate",
              getStartDateForNextDate(
                cadence,
                startDate ?? today,
                value,
                today,
              ),
            );
          }
        }}
      />
      <Button
        variant="ghost"
        color="primary"
        size="compact-sm"
        aria-expanded={areMoreOptionsShown}
        aria-controls={moreOptionsID}
        rightSection={
          areMoreOptionsShown ? (
            <ChevronUpIcon size="1rem" />
          ) : (
            <ChevronDownIcon size="1rem" />
          )
        }
        onClick={() => setAreMoreOptionsShown((isShown) => !isShown)}
      >
        {t("more_options")}
      </Button>
      <Collapse id={moreOptionsID} expanded={areMoreOptionsShown}>
        <Stack gap="0.5rem">
          <Select
            label={t("account")}
            placeholder={t("select_account")}
            data={accountOptions}
            searchable
            clearable
            {...form.getInputProps("accountID")}
            value={form.values.accountID || null}
            onChange={(value) => form.setFieldValue("accountID", value ?? "")}
          />
          <CategorySelect
            label={t("category")}
            categories={allTransactionCategories}
            value={category || null}
            onChange={(value) => form.setFieldValue("category", value)}
            withinPortal
          />
          <Group grow align="flex-start">
            <DateInput
              label={t("start_date")}
              placeholder={t("select_a_date")}
              locale={dayjsLocale}
              valueFormat={longDateFormat}
              {...form.getInputProps("startDate")}
            />
            <DateInput
              label={t("end_date")}
              placeholder={t("select_a_date")}
              locale={dayjsLocale}
              valueFormat={longDateFormat}
              clearable
              {...form.getInputProps("endDate")}
            />
          </Group>
          <NumberInput
            label={t("recurring_grace_period")}
            description={t("recurring_grace_period_description")}
            placeholder={t("recurring_grace_period_automatic")}
            allowDecimal={false}
            allowNegative={false}
            {...form.getInputProps("gracePeriodDays")}
          />
          <Checkbox
            label={t("recurring_rule_active")}
            {...form.getInputProps("isActive", { type: "checkbox" })}
          />
        </Stack>
      </Collapse>
      <RecurringRulePreview
        rule={rule}
        upcomingDates={
          startDate && isCadenceValid && form.values.isActive
            ? getUpcomingRecurringDates(cadence, startDate, endDate, today)
            : []
        }
      />
      <ModalActions
        actionLabel={props.rule ? t("save") : t("add_recurring_rule")}
        isPending={createMutation.isPending || updateMutation.isPending}
        onAction={submit}
        onCancel={props.onCancel}
      />
    </Stack>
  );
};

export default RecurringRuleForm;
