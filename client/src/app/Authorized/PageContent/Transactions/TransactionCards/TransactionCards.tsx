import classes from "./TransactionCards.module.css";

import { Group, Stack } from "@mantine/core";
import { BodyText, Skeleton } from "@teelur/budget-board-ui";
import React from "react";
import { useVirtualizer } from "@tanstack/react-virtual";
import { ITransaction } from "~/models/transaction";

import { useTransactionCategories } from "~/providers/TransactionCategoryProvider/TransactionCategoryProvider";
import { useTranslation } from "react-i18next";
import { InfoIcon } from "lucide-react";
import {
  getTransactionDisplayItems,
  TransactionDisplayItem,
} from "~/helpers/transactions";
import TransactionTransferGroup from "./TransactionTransferGroup";
import TransactionCard from "~/components/TransactionCard/TransactionCard";

interface TransactionCardsProps {
  currentViewTransactions: ITransaction[];
  isQueryPending: boolean;
  selectedIds: Set<string>;
  onToggleSelect: (id: string) => void;
  isViewUpdatePending: boolean;
  expandOnHover?: boolean;
}

const TransactionCards = (props: TransactionCardsProps): React.ReactNode => {
  const skeletonCount = 10;

  const { t } = useTranslation();
  const { allTransactionCategories } = useTransactionCategories();
  const viewportRef = React.useRef<HTMLDivElement>(null);
  const displayItems = React.useMemo(
    () => getTransactionDisplayItems(props.currentViewTransactions),
    [props.currentViewTransactions],
  );
  const virtualizer = useVirtualizer({
    count: displayItems.length,
    getScrollElement: () => viewportRef.current,
    estimateSize: () => 56,
    getItemKey: (index) => {
      const item = displayItems[index];
      return item
        ? `${item.type}-${item.transactions.map((transaction) => transaction.id).join("-")}`
        : index;
    },
    overscan: 5,
  });
  const hasTransactions = props.currentViewTransactions.length > 0;
  const isListPending = props.isQueryPending || props.isViewUpdatePending;

  return (
    <Stack gap="0.5rem" className={classes.container}>
      {props.isQueryPending && !hasTransactions ? (
        Array.from({ length: skeletonCount }).map((_, index) => (
          <Skeleton key={index} height={40} />
        ))
      ) : (
        <div
          ref={viewportRef}
          className={`${classes.viewport}${isListPending && hasTransactions ? ` ${classes.viewportPending}` : ""}`}
          aria-busy={isListPending}
        >
          {hasTransactions ? (
            <div
              className={`${classes.virtualList}${isListPending ? ` ${classes.virtualListPending}` : ""}`}
              style={{ height: virtualizer.getTotalSize() }}
            >
              {virtualizer.getVirtualItems().map((virtualItem) => {
                const displayItem: TransactionDisplayItem | undefined =
                  displayItems[virtualItem.index];

                if (displayItem === undefined) {
                  return null;
                }

                const transaction = displayItem.transactions[0];

                if (transaction === undefined) {
                  return null;
                }

                return (
                  <div
                    key={virtualItem.key}
                    data-index={virtualItem.index}
                    ref={virtualizer.measureElement}
                    className={classes.virtualRow}
                    style={{ transform: `translateY(${virtualItem.start}px)` }}
                  >
                    {displayItem.type === "transfer" ? (
                      <TransactionTransferGroup
                        transactions={displayItem.transactions}
                        categories={allTransactionCategories}
                        selectedIds={props.selectedIds}
                        onToggleSelect={props.onToggleSelect}
                        expandOnHover={props.expandOnHover}
                      />
                    ) : (
                      <TransactionCard
                        transaction={transaction}
                        categories={allTransactionCategories}
                        selected={props.selectedIds.has(transaction.id)}
                        onToggleSelect={props.onToggleSelect}
                        expandOnHover={props.expandOnHover}
                      />
                    )}
                  </div>
                );
              })}
            </div>
          ) : (
            <Group justify="center" align="center" gap="0.5rem">
              <InfoIcon size={20} color="var(--bbui-color-text-muted)" />
              <BodyText tone="muted" size="sm">
                {t("no_transactions")}
              </BodyText>
            </Group>
          )}
        </div>
      )}
    </Stack>
  );
};

export default TransactionCards;
