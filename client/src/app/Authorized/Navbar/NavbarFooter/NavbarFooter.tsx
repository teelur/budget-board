import classes from "../Navbar.module.css";

import { Group, Stack } from "@mantine/core";
import {
  ArrowUpRightIcon,
  CircleArrowUpIcon,
  CircleUserRoundIcon,
} from "lucide-react";
import { SiGithub } from "@icons-pack/react-simple-icons";
import {
  ActionIcon,
  BodyText,
  budgetBoardColors,
  Divider,
  Tooltip,
} from "@teelur/budget-board-ui";
import { darkContrastGhostActionIconStyle } from "../darkActionIconStyles";
import React from "react";
import { useTranslation } from "react-i18next";
import { APP_REPOSITORY } from "~/helpers/appUpdates";
import { useAppUpdateQuery } from "~/hooks/queries/useAppUpdateQuery";

interface NavbarFooterProps {
  showExpandedNav: boolean;
  username?: string | null;
}

const NavbarFooter = ({
  showExpandedNav,
  username,
}: NavbarFooterProps): React.ReactNode => {
  const { t } = useTranslation();
  const { data: update } = useAppUpdateQuery();
  const version = import.meta.env.VITE_VERSION;
  const repositoryUrl = `https://github.com/${APP_REPOSITORY}`;
  const updateLabel = update
    ? t("update_available", { version: update.latestVersion })
    : undefined;
  const currentVersionLabel = t("current_version", { version });
  const usernameLabel = username ? t("signed_in_as", { username }) : "";
  const versionTextRef = React.useRef<HTMLDivElement>(null);
  const [isVersionTruncated, setIsVersionTruncated] = React.useState(false);
  const openExternalLink = (url: string) => {
    window.open(url, "_blank", "noopener,noreferrer");
  };

  React.useEffect(() => {
    const versionText = versionTextRef.current?.querySelector<HTMLElement>("p");
    if (!versionText) {
      return;
    }

    const updateTruncationState = () => {
      setIsVersionTruncated(versionText.scrollWidth > versionText.clientWidth);
    };

    updateTruncationState();
    const observer = new ResizeObserver(updateTruncationState);
    observer.observe(versionText);

    return () => observer.disconnect();
  }, [currentVersionLabel, showExpandedNav]);

  const currentUser = username ? (
    <Tooltip label={usernameLabel} position="right">
      <Group
        className={`${classes.currentUser} ${showExpandedNav ? "" : classes.currentUserCollapsed}`}
        gap="0.5rem"
        justify={showExpandedNav ? "flex-start" : "center"}
        wrap="nowrap"
        role="group"
        aria-label={usernameLabel}
      >
        <CircleUserRoundIcon
          color="currentColor"
          size="1.25rem"
          aria-hidden="true"
        />
        {showExpandedNav && (
          <BodyText
            className={classes.currentUserLabel}
            c="inherit"
            size="xs"
            fw={500}
            truncate
          >
            {username}
          </BodyText>
        )}
      </Group>
    </Tooltip>
  ) : null;

  if (!showExpandedNav) {
    return (
      <Stack
        className={`${classes.footer} ${classes.footerCollapsed}`}
        gap="0.5rem"
      >
        <Divider w="100%" />
        {update && updateLabel && (
          <Tooltip label={updateLabel} position="right">
            <ActionIcon
              variant="ghost"
              color="primary"
              size="xs"
              onClick={() => openExternalLink(update.url)}
              aria-label={updateLabel}
            >
              <CircleArrowUpIcon size="1.25rem" />
            </ActionIcon>
          </Tooltip>
        )}
        {currentUser}
        <Tooltip
          label={currentVersionLabel}
          position="right"
          disabled={!isVersionTruncated}
        >
          <div
            ref={versionTextRef}
            className={classes.collapsedVersionTooltipTarget}
          >
            <BodyText
              className={classes.collapsedVersion}
              size="xs"
              ta="center"
              c={budgetBoardColors.dark.textPrimary}
            >
              {version}
            </BodyText>
          </div>
        </Tooltip>
      </Stack>
    );
  }

  return (
    <Stack className={classes.footer} gap="0.5rem">
      <Divider w="100%" />
      {update && updateLabel && (
        <a
          href={update.url}
          target="_blank"
          rel="noreferrer"
          aria-label={updateLabel}
          className={classes.updateLink}
        >
          <Group gap="xs" wrap="nowrap">
            <CircleArrowUpIcon className={classes.updateGlyph} size="1.25rem" />
            <Stack className={classes.updateText} gap={0}>
              <BodyText tone="heading" size="xs" fw={600}>
                {updateLabel}
              </BodyText>
              <BodyText tone="secondary" size="xs" truncate fw={500}>
                {t("view_update")}
              </BodyText>
            </Stack>
            <ArrowUpRightIcon size="0.9rem" />
          </Group>
        </a>
      )}
      {currentUser}
      <Group
        className={classes.versionRow}
        gap="xs"
        justify="space-between"
        wrap="nowrap"
      >
        <Tooltip
          label={currentVersionLabel}
          position="right"
          disabled={!isVersionTruncated}
        >
          <div ref={versionTextRef} className={classes.versionText}>
            <BodyText
              tone="primary"
              size="xs"
              fw={500}
              truncate
              c={budgetBoardColors.dark.textPrimary}
            >
              {currentVersionLabel}
            </BodyText>
          </div>
        </Tooltip>
        <Tooltip label={t("github_repository")} position="right">
          <ActionIcon
            variant="ghost"
            color="contrast"
            size="xs"
            style={darkContrastGhostActionIconStyle}
            onClick={() => openExternalLink(repositoryUrl)}
            aria-label={t("github_repository")}
          >
            <SiGithub size="1.15rem" />
          </ActionIcon>
        </Tooltip>
      </Group>
    </Stack>
  );
};

export default NavbarFooter;
