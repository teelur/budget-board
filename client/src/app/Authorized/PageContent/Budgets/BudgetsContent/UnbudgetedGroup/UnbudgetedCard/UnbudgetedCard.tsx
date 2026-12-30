import { Group, Stack } from "@mantine/core";
import {
  ActionIcon,
  AmountText,
  BodyText,
  Card,
  LoadingOverlay,
} from "@teelur/budget-board-ui";
import { PlusIcon } from "lucide-react";
import React from "react";
import { usePrivacyMode } from "~/providers/PrivacyModeProvider/PrivacyModeProvider";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";
import { ICategoryNode } from "~/models/category";
import UnbudgetedChildCard from "./UnbudgetedChildCard/UnbudgetedChildCard";
import { roundAwayFromZero } from "~/helpers/utils";
import { uncategorizedTransactionCategory } from "~/models/transaction";
import { useTranslation } from "react-i18next";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import { useCreateBudgetMutation } from "~/hooks/mutations/budgets/useCreateBudgetMutation";
import { getCategoryIcon } from "~/helpers/category";
import { useTransactionCategories } from "~/providers/TransactionCategoryProvider/TransactionCategoryProvider";
import { SignDisplay } from "~/helpers/currency";

interface UnbudgetedCardProps {
  categoryTree: ICategoryNode;
  categoryToTransactionsTotalMap: Map<string, number>;
  categoryToDirectTransactionsTotalMap: Map<string, number>;
  selectedDate: Date | null;
  openDetails: (
    category: string,
    month: Date | null,
    directParentOnly?: boolean,
  ) => void;
}

const UnbudgetedCard = (props: UnbudgetedCardProps): React.ReactNode => {
  const { t } = useTranslation();
  const { dayjs, intlLocale } = useLocale();
  const { isPrivacyModeEnabled } = usePrivacyMode();
  const { preferredCurrency } = useUserSettings();
  const { allTransactionCategories } = useTransactionCategories();
  const createBudgetMutation = useCreateBudgetMutation();

  if (
    roundAwayFromZero(
      props.categoryToTransactionsTotalMap.get(
        props.categoryTree.value.toLocaleLowerCase(),
      ) ?? 0,
    ) === 0
  ) {
    return null;
  }

  const categoryIcon = getCategoryIcon(
    props.categoryTree.value,
    allTransactionCategories,
  );

  const getUnbudgetedChildCards = (): React.ReactNode => {
    const childCards: React.ReactNode[] = [];

    props.categoryTree.subCategories.forEach((subCategory) => {
      if (
        !props.categoryToTransactionsTotalMap.has(
          subCategory.value.toLocaleLowerCase(),
        )
      ) {
        return;
      }
      childCards.push(
        <UnbudgetedChildCard
          key={subCategory.value}
          category={subCategory.value}
          amount={props.categoryToTransactionsTotalMap.get(
            subCategory.value.toLocaleLowerCase(),
          )!}
          selectedDate={props.selectedDate}
          icon={getCategoryIcon(subCategory.value, allTransactionCategories)}
          openDetails={props.openDetails}
        />,
      );
    });

    const directAmount =
      props.categoryToDirectTransactionsTotalMap.get(
        props.categoryTree.value.toLocaleLowerCase(),
      ) ?? 0;
    if (
      props.categoryTree.value.length > 0 &&
      roundAwayFromZero(directAmount) !== 0
    ) {
      childCards.push(
        <UnbudgetedChildCard
          key={`${props.categoryTree.value}-no-subcategory`}
          category={t("no_subcategory")}
          amount={directAmount}
          selectedDate={props.selectedDate}
          icon=""
          openDetails={props.openDetails}
          directParentCategory={props.categoryTree.value}
          isDirectParentOnly
        />,
      );
    }

    if (childCards.length === 0) {
      return null;
    }

    return <Stack gap="0.5rem">{childCards}</Stack>;
  };

  return (
    <Stack gap="0.5rem" w="100%">
      <Card
        surface="elevated"
        onClick={() => {
          if (props.selectedDate) {
            props.openDetails(props.categoryTree.value, props.selectedDate);
          }
        }}
        py="0.25rem"
        px="0.5rem"
        hoverable
      >
        <LoadingOverlay visible={createBudgetMutation.isPending} />
        <Group w="100%" justify="space-between">
          <BodyText tone="primary" size="md" fw={500}>
            {categoryIcon.length > 0 ? `${categoryIcon} ` : ""}
            {props.categoryTree.value.length === 0
              ? t(uncategorizedTransactionCategory)
              : props.categoryTree.value}
          </BodyText>
          <Group gap="sm">
            <AmountText
              amount={
                props.categoryToTransactionsTotalMap.get(
                  props.categoryTree.value.toLocaleLowerCase(),
                ) ?? 0
              }
              size="md"
              isSensitive={isPrivacyModeEnabled}
              currency={preferredCurrency}
              decimalPlaces={0}
              locale={intlLocale}
              signDisplay={SignDisplay.Auto}
            />
            {props.selectedDate && props.categoryTree.value.length !== 0 && (
              <ActionIcon
                variant="filled"
                color="primary"
                size="compact-xs"
                onClick={(event) => {
                  event.stopPropagation();
                  createBudgetMutation.mutate([
                    {
                      month: dayjs(props.selectedDate!).format("YYYY-MM-DD"),
                      category: props.categoryTree.value,
                      limit: Math.round(
                        Math.abs(
                          props.categoryToTransactionsTotalMap.get(
                            props.categoryTree.value.toLocaleLowerCase(),
                          ) ?? 0,
                        ),
                      ),
                    },
                  ]);
                }}
              >
                <PlusIcon size={20} />
              </ActionIcon>
            )}
          </Group>
        </Group>
      </Card>
      {getUnbudgetedChildCards()}
    </Stack>
  );
};

export default UnbudgetedCard;
