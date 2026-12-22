import { ActionIcon, Tooltip } from "@teelur/budget-board-ui";
import { CloudSyncIcon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import { useSyncMutation } from "~/hooks/mutations/sync/useSyncMutation";

const SyncButton = (): React.ReactNode => {
  const { t } = useTranslation();
  const syncMutation = useSyncMutation();

  const syncLabel = t("sync");

  return (
    <Tooltip label={syncLabel}>
      <ActionIcon
        variant="ghost"
        color="contrast"
        size="sm"
        aria-label={syncLabel}
        loading={syncMutation.isPending}
        onClick={() => syncMutation.mutateAsync()}
      >
        <CloudSyncIcon size={20} />
      </ActionIcon>
    </Tooltip>
  );
};

export default SyncButton;
