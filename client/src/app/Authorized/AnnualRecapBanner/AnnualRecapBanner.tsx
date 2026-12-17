import { Group } from "@mantine/core";
import { ActionIcon, Alert, BodyText, Button } from "@teelur/budget-board-ui";
import { SparklesIcon, XIcon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import { useLocation, useNavigate } from "react-router";
import {
  getAnnualRecapBannerStorageKeys,
  shouldShowAnnualRecapBanner,
} from "~/helpers/annualRecapBanner";
import { isAnnualRecapAvailable } from "~/helpers/annualRecap";

const AnnualRecapBanner = (): React.ReactNode => {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const location = useLocation();
  const [currentDate, setCurrentDate] = React.useState(() => new Date());
  const year = currentDate.getFullYear();
  const keys = getAnnualRecapBannerStorageKeys(year);
  const [isVisible, setIsVisible] = React.useState(() => {
    if (typeof window === "undefined") {
      return false;
    }

    return shouldShowAnnualRecapBanner(
      currentDate,
      window.sessionStorage.getItem(keys.dismissedForSession) === "true",
      window.localStorage.getItem(keys.dismissedPermanently) === "true",
    );
  });

  React.useEffect(() => {
    const now = new Date();
    const nextMonth = new Date(
      now.getFullYear(),
      now.getMonth() + 1,
      1,
    ).getTime();
    const timeout = window.setTimeout(
      () => setCurrentDate(new Date()),
      nextMonth - now.getTime() + 1,
    );

    return () => window.clearTimeout(timeout);
  }, [currentDate]);

  React.useEffect(() => {
    setIsVisible(
      shouldShowAnnualRecapBanner(
        currentDate,
        window.sessionStorage.getItem(keys.dismissedForSession) === "true",
        window.localStorage.getItem(keys.dismissedPermanently) === "true",
      ),
    );
  }, [currentDate, keys.dismissedForSession, keys.dismissedPermanently]);

  if (
    !isAnnualRecapAvailable(currentDate) ||
    !isVisible ||
    location.pathname === "/year-in-review"
  ) {
    return null;
  }

  return (
    <Alert color="accent" variant="light" w="100%">
      <Group justify="space-between" align="center" gap="0.5rem" wrap="wrap">
        <Group gap="0.25rem" wrap="nowrap">
          <SparklesIcon size="1rem" aria-hidden="true" />
          <BodyText tone="heading" size="sm" fw={500}>
            {t("annual_recap_banner_title", { year })}
          </BodyText>
        </Group>
        <Group gap={4} wrap="nowrap">
          <Button
            variant="ghost"
            color="contrast"
            size="compact-sm"
            onClick={() => navigate("/year-in-review")}
          >
            {t("annual_recap_banner_view")}
          </Button>
          <Button
            variant="ghost"
            color="contrast"
            size="compact-sm"
            onClick={() => {
              window.localStorage.setItem(keys.dismissedPermanently, "true");
              setIsVisible(false);
            }}
          >
            {t("annual_recap_banner_dont_show_again")}
          </Button>
          <ActionIcon
            variant="ghost"
            color="contrast"
            size="compact-sm"
            aria-label={t("close")}
            onClick={() => {
              window.sessionStorage.setItem(keys.dismissedForSession, "true");
              setIsVisible(false);
            }}
          >
            <XIcon size="1rem" />
          </ActionIcon>
        </Group>
      </Group>
    </Alert>
  );
};

export default AnnualRecapBanner;
