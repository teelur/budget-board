import classes from "./Navbar.module.css";

import {
  Burger,
  Flex,
  ScrollArea,
  Stack,
  useComputedColorScheme,
} from "@mantine/core";
import { ActionIcon, NavbarLink, Tooltip } from "@teelur/budget-board-ui";
import { darkTextPrimaryGhostActionIconStyle } from "./darkActionIconStyles";
import {
  getNavbarBurgerColor,
  openNavbarBurgerStyles,
} from "../navbarBurgerAppearance";
import {
  ArrowLeftFromLineIcon,
  ArrowRightFromLineIcon,
  BanknoteArrowDownIcon,
  BanknoteIcon,
  CalculatorIcon,
  ChartNoAxesColumnIncreasingIcon,
  GoalIcon,
  HouseIcon,
  LandmarkIcon,
  LayoutDashboardIcon,
  LogOutIcon,
  SettingsIcon,
} from "lucide-react";
import NavbarFooter from "./NavbarFooter/NavbarFooter";
import { useTranslation } from "react-i18next";
import { useNavigate, useLocation } from "react-router";
import { useLogoutMutation } from "~/hooks/mutations/auth/useLogoutMutation";
import { useApplicationUserNavigationState } from "~/hooks/queries/useApplicationUserNavigationState";
import React from "react";

interface NavbarProps {
  isNavbarOpen: boolean;
  toggleNavbar: () => void;
  closeNavbar: () => void;
  isMobile: boolean;
  isNavbarExpanded: boolean;
  toggleNavbarExpanded: () => void;
}

interface NavbarSettingsItem {
  path: string;
  label: string;
}

interface NavbarItem {
  icon: React.ReactNode;
  path: string;
  label: string;
  settings?: NavbarSettingsItem[];
}

const isPathActive = (pathname: string, path: string) =>
  pathname === path || pathname.startsWith(`${path}/`);

const Navbar = (props: NavbarProps) => {
  const { t } = useTranslation();
  const computedColorScheme = useComputedColorScheme();
  const navigate = useNavigate();
  const location = useLocation();
  const logoutMutation = useLogoutMutation();
  const applicationUserNavigationState = useApplicationUserNavigationState();

  const sidebarItems: NavbarItem[] = [
    {
      icon: <LayoutDashboardIcon color="currentColor" />,
      path: "/dashboard",
      label: t("dashboard"),
    },
    {
      icon: <LandmarkIcon color="currentColor" />,
      path: "/accounts",
      label: t("accounts"),
      settings: [
        { path: "/accounts/settings/account-types", label: t("account_types") },
        { path: "/accounts/settings/deleted", label: t("deleted_accounts") },
      ],
    },
    {
      icon: <HouseIcon color="currentColor" />,
      path: "/assets",
      label: t("assets"),
      settings: [
        { path: "/assets/settings/asset-types", label: t("asset_types") },
        { path: "/assets/settings/deleted", label: t("deleted_assets") },
      ],
    },
    {
      icon: <BanknoteIcon color="currentColor" />,
      path: "/transactions",
      label: t("transactions"),
      settings: [
        { path: "/transactions/settings/categories", label: t("categories") },
        {
          path: "/transactions/settings/auto-categorizer",
          label: t("auto_categorizer"),
        },
        { path: "/transactions/settings/rules", label: t("automatic_rules") },
        {
          path: "/transactions/settings/recurring",
          label: t("recurring_transactions"),
        },
        {
          path: "/transactions/settings/deleted",
          label: t("deleted_transactions"),
        },
      ],
    },
    {
      icon: <CalculatorIcon color="currentColor" />,
      path: "/budgets",
      label: t("budgets"),
      settings: [{ path: "/budgets/settings", label: t("settings") }],
    },
    {
      icon: <GoalIcon color="currentColor" />,
      path: "/goals",
      label: t("goals"),
    },
    {
      icon: <ChartNoAxesColumnIncreasingIcon color="currentColor" />,
      path: "/trends",
      label: t("trends"),
    },
  ];

  const settingsItem: NavbarItem = {
    icon: <SettingsIcon color="currentColor" />,
    path: "/settings",
    label: t("settings"),
    settings: [
      { path: "/settings/user", label: t("user_settings") },
      { path: "/settings/notifications", label: t("notification_settings") },
      { path: "/settings/security", label: t("security") },
      { path: "/settings/advanced", label: t("advanced_settings") },
      ...(applicationUserNavigationState.isSuperuser
        ? [
            { path: "/settings/user-management", label: t("user_management") },
            { path: "/settings/admin-history", label: t("admin_history") },
            {
              path: "/settings/database-backups",
              label: t("database_backups"),
            },
          ]
        : []),
    ],
  };
  const activeSettingsGroupPath = [...sidebarItems, settingsItem].find(
    (item) =>
      item.settings?.length && isPathActive(location.pathname, item.path),
  )?.path;
  const [expandedGroups, setExpandedGroups] = React.useState<Set<string>>(
    () => new Set(),
  );

  React.useEffect(() => {
    setExpandedGroups(
      activeSettingsGroupPath ? new Set([activeSettingsGroupPath]) : new Set(),
    );
  }, [activeSettingsGroupPath, location.pathname]);

  const showExpandedNav = props.isMobile || props.isNavbarExpanded;

  const navigateTo = (path: string) => {
    navigate(path);
    props.closeNavbar();
  };

  const setGroupExpanded = (path: string, expanded: boolean) => {
    setExpandedGroups((groups) => {
      const nextGroups = new Set(groups);

      if (expanded) nextGroups.add(path);
      else nextGroups.delete(path);

      return nextGroups;
    });
  };

  const renderNavbarItem = (item: NavbarItem) => {
    const isActive = isPathActive(location.pathname, item.path);
    const hasSettings = Boolean(item.settings?.length);
    const isGroupExpanded = showExpandedNav && expandedGroups.has(item.path);

    return (
      <Flex key={item.path} gap={0} className={classes.itemGroup}>
        <NavbarLink
          icon={item.icon}
          label={item.label}
          active={isActive}
          showLabel={showExpandedNav}
          items={item.settings?.map((setting) => ({
            id: setting.path,
            label: setting.label,
            active: isPathActive(location.pathname, setting.path),
            onClick: () => navigateTo(setting.path),
          }))}
          expanded={isGroupExpanded}
          onExpandedChange={(expanded) => setGroupExpanded(item.path, expanded)}
          expandLabel={hasSettings ? t("expand_sidebar_group") : undefined}
          collapseLabel={hasSettings ? t("collapse_sidebar_group") : undefined}
          onClick={() => navigateTo(item.path)}
        />
      </Flex>
    );
  };

  return (
    <ScrollArea h="100%" type="never">
      <Stack justify="space-between" mih="100vh" p="6px" w="100%" gap={0}>
        <Stack justify="center" align="center" gap="0.0625rem" w="100%">
          <Burger
            opened={props.isNavbarOpen}
            color={getNavbarBurgerColor(
              props.isNavbarOpen,
              computedColorScheme === "dark",
            )}
            styles={props.isNavbarOpen ? openNavbarBurgerStyles : undefined}
            className={classes.burger}
            m="0.25rem"
            onClick={props.toggleNavbar}
            hiddenFrom="xs"
            size="md"
          />
          <Tooltip
            label={
              props.isNavbarExpanded
                ? t("collapse_sidebar")
                : t("expand_sidebar")
            }
            position="right"
          >
            <ActionIcon
              variant="ghost"
              color="contrast"
              size="sm"
              style={darkTextPrimaryGhostActionIconStyle}
              visibleFrom="xs"
              className={`${classes.sidebarToggle} ${props.isNavbarExpanded ? classes.sidebarToggleExpanded : ""}`}
              aria-label={
                props.isNavbarExpanded
                  ? t("collapse_sidebar")
                  : t("expand_sidebar")
              }
              onClick={props.toggleNavbarExpanded}
            >
              {props.isNavbarExpanded ? (
                <ArrowLeftFromLineIcon size="1.25rem" />
              ) : (
                <ArrowRightFromLineIcon size="1.25rem" />
              )}
            </ActionIcon>
          </Tooltip>
          <Stack w="100%" gap="0.25rem">
            {sidebarItems.map(renderNavbarItem)}
          </Stack>
        </Stack>
        <Stack justify="center" align="center" gap="0.25rem" w="100%">
          <NavbarLink
            icon={<BanknoteArrowDownIcon color="currentColor" />}
            label={t("external_accounts")}
            active={isPathActive(location.pathname, "/external-accounts")}
            showLabel={showExpandedNav}
            onClick={() => navigateTo("/external-accounts")}
          />
          {renderNavbarItem(settingsItem)}
          <NavbarLink
            icon={<LogOutIcon color="currentColor" />}
            label={t("logout")}
            showLabel={showExpandedNav}
            onClick={() => logoutMutation.mutate()}
          />
          <NavbarFooter
            showExpandedNav={showExpandedNav}
            username={applicationUserNavigationState.username}
          />
        </Stack>
      </Stack>
    </ScrollArea>
  );
};

export default Navbar;
