import { Stack } from "@mantine/core";
import { BodyText, Button, Skeleton } from "@teelur/budget-board-ui";
import { PlusIcon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import { useNotificationDestinationMutations } from "~/hooks/mutations/useNotificationDestinationMutations";
import { useNotificationDestinationsQuery } from "~/hooks/queries/useNotificationDestinationsQuery";
import type { INotificationDestinationResponse } from "~/models/notificationDestination";
import DeleteNotificationDestinationModal from "../DeleteNotificationDestinationModal/DeleteNotificationDestinationModal";
import NotificationDestinationCard from "../NotificationDestinationCard/NotificationDestinationCard";
import NotificationDestinationEditForm from "../NotificationDestinationEditForm/NotificationDestinationEditForm";
import NotificationDestinationFields from "../NotificationDestinationFields/NotificationDestinationFields";
import SettingSectionHeading from "~/components/SettingSectionHeading/SettingSectionHeading";

interface NotificationDestinationsProps {
  isSuperuser: boolean;
}

const NotificationDestinations = ({
  isSuperuser,
}: NotificationDestinationsProps): React.ReactNode => {
  const { t } = useTranslation();
  const destinations = useNotificationDestinationsQuery();
  const { remove } = useNotificationDestinationMutations();
  const [form, setForm] = React.useState<
    INotificationDestinationResponse | "new" | null
  >(null);
  const [toDelete, setToDelete] =
    React.useState<INotificationDestinationResponse | null>(null);
  const closeForm = () => setForm(null);

  return (
    <>
      <Stack gap="0.5rem">
        <SettingSectionHeading
          title={t("notification_destinations")}
          description={t("notification_destinations_description")}
          action={
            destinations.isSuccess && (
              <Button
                variant="filled"
                color="primary"
                size="compact-sm"
                leftSection={<PlusIcon size="1rem" />}
                onClick={() => setForm("new")}
              >
                {t("notification_add_destination")}
              </Button>
            )
          }
        />
        {destinations.isPending ? (
          <Skeleton height={80} />
        ) : destinations.isError ? (
          <BodyText tone="muted" size="sm" ta="center">
            {t("notification_load_error")}
          </BodyText>
        ) : destinations.data.length === 0 ? (
          <BodyText tone="muted" size="sm" ta="center">
            {t("notification_no_destinations")}
          </BodyText>
        ) : (
          destinations.data.map((destination) => (
            <NotificationDestinationCard
              key={destination.id}
              destination={destination}
              isSuperuser={isSuperuser}
              onEdit={() => setForm(destination)}
              onDelete={() => setToDelete(destination)}
            />
          ))
        )}
      </Stack>
      {form === "new" && (
        <NotificationDestinationFields
          isSuperuser={isSuperuser}
          onClose={closeForm}
        />
      )}
      {form !== null && form !== "new" && (
        <NotificationDestinationEditForm
          destination={form}
          isSuperuser={isSuperuser}
          onClose={closeForm}
        />
      )}
      <DeleteNotificationDestinationModal
        destination={toDelete}
        isPending={remove.isPending}
        onClose={() => setToDelete(null)}
        onConfirm={(id) =>
          remove.mutate(id, {
            onSuccess: () => setToDelete(null),
          })
        }
      />
    </>
  );
};

export default NotificationDestinations;
