import { NotificationType, showNotification } from "~/helpers/notifications";
import { AxiosError } from "axios";
import React from "react";
import { useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import {
  accountsQueryKey,
  balancesQueryKey,
  goalsQueryKey,
  institutionsQueryKey,
  invalidateRecurringQueries,
  transactionImportJobQueryKey,
  transactionsQueryKey,
} from "~/helpers/requests";
import { ITransactionImportJobResponse } from "~/models/transaction";
import {
  transactionImportJobTerminalStatuses,
  useTransactionImportJobQuery,
} from "~/hooks/queries/useTransactionImportJobQuery";
import { useCancelTransactionImportJobMutation } from "~/hooks/mutations/transactions/useCancelTransactionImportJobMutation";

const transactionImportJobStorageKey = "budget-board:transaction-import-job";

interface TransactionImportJobContextValue {
  activeJobId: string | null;
  job: ITransactionImportJobResponse | undefined;
  isLoading: boolean;
  isCancelling: boolean;
  startImport: (jobId: string) => void;
  cancelImport: () => Promise<void>;
  dismissImport: () => void;
}

export const TransactionImportJobContext =
  React.createContext<TransactionImportJobContextValue | null>(null);

const getStoredJobId = () => {
  if (typeof window === "undefined") {
    return null;
  }

  return window.localStorage.getItem(transactionImportJobStorageKey);
};

const removeStoredJobId = () => {
  if (typeof window !== "undefined") {
    window.localStorage.removeItem(transactionImportJobStorageKey);
  }
};

export const TransactionImportJobProvider = ({
  children,
}: {
  children: React.ReactNode;
}): React.ReactNode => {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [activeJobId, setActiveJobId] = React.useState<string | null>(
    getStoredJobId,
  );
  const [completedJob, setCompletedJob] = React.useState<
    ITransactionImportJobResponse | undefined
  >();
  const cancelImportMutation = useCancelTransactionImportJobMutation();
  const handledJobId = React.useRef<string | null>(null);
  const activeJobIdRef = React.useRef(activeJobId);
  const importJobQuery = useTransactionImportJobQuery(activeJobId);

  activeJobIdRef.current = activeJobId;

  React.useEffect(() => {
    const error = importJobQuery.error as AxiosError | null;
    if (!importJobQuery.isError || error?.response?.status !== 404) {
      return;
    }

    removeStoredJobId();
    setActiveJobId(null);
  }, [importJobQuery.error, importJobQuery.isError]);

  React.useEffect(() => {
    const importJob = importJobQuery.data;
    if (
      !importJob ||
      handledJobId.current === importJob.id ||
      !transactionImportJobTerminalStatuses.includes(
        importJob.status as (typeof transactionImportJobTerminalStatuses)[number],
      )
    ) {
      return;
    }

    handledJobId.current = importJob.id;

    void Promise.all([
      queryClient.invalidateQueries({ queryKey: [transactionsQueryKey] }),
      invalidateRecurringQueries(queryClient),
      queryClient.invalidateQueries({ queryKey: [balancesQueryKey] }),
      queryClient.invalidateQueries({ queryKey: [accountsQueryKey] }),
      queryClient.invalidateQueries({ queryKey: [institutionsQueryKey] }),
      queryClient.invalidateQueries({ queryKey: [goalsQueryKey] }),
    ]).then(() => {
      if (activeJobIdRef.current !== importJob.id) {
        return;
      }

      setCompletedJob(importJob);
      removeStoredJobId();
      setActiveJobId(null);
      showNotification({
        type:
          importJob.status === "Failed"
            ? NotificationType.Error
            : importJob.status === "Cancelled" ||
                importJob.status === "CompletedWithErrors"
              ? NotificationType.Warning
              : NotificationType.Success,
        message: t(
          importJob.status === "Failed"
            ? "import_failed"
            : importJob.status === "Cancelled"
              ? "import_stopped"
              : importJob.status === "CompletedWithErrors"
                ? "import_completed_with_errors"
                : "import_completed_successfully",
        ),
      });
    });
  }, [importJobQuery.data, queryClient, t]);

  const startImport = (jobId: string) => {
    window.localStorage.setItem(transactionImportJobStorageKey, jobId);
    handledJobId.current = null;
    setCompletedJob(undefined);
    setActiveJobId(jobId);
  };

  const cancelImport = async () => {
    if (!activeJobId) {
      return;
    }

    const response = await cancelImportMutation.mutateAsync(activeJobId);
    queryClient.setQueryData(
      [transactionImportJobQueryKey, activeJobId],
      response.data as ITransactionImportJobResponse,
    );
  };

  const dismissImport = () => {
    setCompletedJob(undefined);
    if (activeJobId === null) {
      queryClient.removeQueries({
        queryKey: [transactionImportJobQueryKey],
      });
    }
  };

  const value = {
    activeJobId,
    job: importJobQuery.data ?? completedJob,
    isLoading: activeJobId !== null && importJobQuery.isPending,
    isCancelling: cancelImportMutation.isPending,
    startImport,
    cancelImport,
    dismissImport,
  };

  return (
    <TransactionImportJobContext.Provider value={value}>
      {children}
    </TransactionImportJobContext.Provider>
  );
};

export const useTransactionImportJob = () => {
  const context = React.useContext(TransactionImportJobContext);
  if (!context) {
    throw new Error(
      "useTransactionImportJob must be used within TransactionImportJobProvider",
    );
  }

  return context;
};
