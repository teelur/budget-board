import { Group, Stack } from "@mantine/core";
import {
  BodyText,
  Button,
  Checkbox,
  Popover,
  Skeleton,
} from "@teelur/budget-board-ui";
import React from "react";
import { IUserSettingsUpdateRequest } from "~/models/userSettings";
import { useTranslation } from "react-i18next";
import { useTransactionCategories } from "~/providers/TransactionCategoryProvider/TransactionCategoryProvider";
import { defaultGuid } from "~/models/applicationUser";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";
import { useTransactionsQuery } from "~/hooks/queries/useTransactionsQuery";
import { useUpdateUserSettingsMutation } from "~/hooks/mutations/userSettings/useUpdateUserSettingsMutation";
import { areStringsEqual } from "~/helpers/utils";
import SettingRow from "~/components/SettingRow/SettingRow";

const DisableBuiltInTransactionCategories = (): React.ReactNode => {
  const { t } = useTranslation();
  const { allTransactionCategories, customTransactionCategories } =
    useTransactionCategories();
  const { disableBuiltInTransactionCategories } = useUserSettings();
  const transactionsQuery = useTransactionsQuery({
    includeHiddenCategory: true,
    includeHiddenAccounts: true,
  });
  const updateUserSettingsMutation = useUpdateUserSettingsMutation();
  const [isConfirmationOpen, setIsConfirmationOpen] = React.useState(false);

  if (transactionsQuery.isPending) {
    return <Skeleton height={75} />;
  }

  const builtInCategoryValues = new Set(
    allTransactionCategories
      .filter(
        (c) =>
          c.id === defaultGuid &&
          !areStringsEqual(c.value, "hide from budgets") &&
          // "Goals" stays when built-in categories are turned off.
          !areStringsEqual(c.value, "goals"),
      )
      .map((c) => c.value.toLowerCase()),
  );

  const transactionsUsingBuiltIn = (transactionsQuery.data ?? []).filter(
    (tx) =>
      (tx.category != null &&
        builtInCategoryValues.has(tx.category.toLowerCase())) ||
      (tx.subcategory != null &&
        builtInCategoryValues.has(tx.subcategory.toLowerCase())),
  );

  const customCategoriesWithBuiltInParent = customTransactionCategories.filter(
    (c) => c.parent !== "" && builtInCategoryValues.has(c.parent.toLowerCase()),
  );

  const hasBlockingReferences =
    transactionsUsingBuiltIn.length > 0 ||
    customCategoriesWithBuiltInParent.length > 0;
  const shouldConfirmDisable =
    !disableBuiltInTransactionCategories && hasBlockingReferences;

  const blockingReasons: string[] = [];
  if (transactionsUsingBuiltIn.length > 0) {
    blockingReasons.push(
      t("disable_built_in_transaction_categories_blocked_transactions", {
        count: transactionsUsingBuiltIn.length,
      }),
    );
  }
  if (customCategoriesWithBuiltInParent.length > 0) {
    blockingReasons.push(
      t("disable_built_in_transaction_categories_blocked_custom_categories", {
        count: customCategoriesWithBuiltInParent.length,
      }),
    );
  }

  const handleToggle = () => {
    updateUserSettingsMutation.mutate({
      disableBuiltInTransactionCategories: !disableBuiltInTransactionCategories,
    } as IUserSettingsUpdateRequest);
  };

  const toggle = (
    <Checkbox
      aria-label={t("built_in_transaction_categories")}
      checked={!disableBuiltInTransactionCategories}
      disabled={updateUserSettingsMutation.isPending}
      onChange={
        shouldConfirmDisable ? () => setIsConfirmationOpen(true) : handleToggle
      }
    />
  );

  return (
    <SettingRow
      layout="compact"
      title={t("built_in_transaction_categories")}
      description={t("disable_built_in_transaction_categories_description")}
      status={blockingReasons.map((reason, i) => (
        <BodyText c="var(--bbui-color-warning)" size="sm" key={i}>
          {reason}
        </BodyText>
      ))}
    >
      {shouldConfirmDisable ? (
        <Popover
          opened={isConfirmationOpen}
          onChange={setIsConfirmationOpen}
          position="bottom-end"
          withArrow
        >
          <Popover.Target>
            <div>{toggle}</div>
          </Popover.Target>
          <Popover.Dropdown maw={350}>
            <Stack gap="0.25rem">
              <BodyText tone="primary" size="xs">
                {t("disable_built_in_transaction_categories_warning")}
              </BodyText>
              {blockingReasons.map((reason, i) => (
                <BodyText tone="primary" size="xs" fw={500} key={i}>
                  {reason}
                </BodyText>
              ))}
              <Group justify="flex-end" gap="0.5rem">
                <Button
                  variant="filled"
                  color="neutral"
                  size="xs"
                  onClick={() => setIsConfirmationOpen(false)}
                >
                  {t("cancel")}
                </Button>
                <Button
                  variant="filled"
                  color="error"
                  size="xs"
                  loading={updateUserSettingsMutation.isPending}
                  onClick={() => {
                    setIsConfirmationOpen(false);
                    handleToggle();
                  }}
                >
                  {t("confirm_disable_built_in_transaction_categories")}
                </Button>
              </Group>
            </Stack>
          </Popover.Dropdown>
        </Popover>
      ) : (
        toggle
      )}
    </SettingRow>
  );
};

export default DisableBuiltInTransactionCategories;
