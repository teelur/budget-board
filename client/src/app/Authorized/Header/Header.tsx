import BudgetBoardLogo from "~/components/ui/BudgetBoardLogo/BudgetBoardLogo";
import classes from "./Header.module.css";

import { Box, Burger, Group, useComputedColorScheme } from "@mantine/core";
import PrivacyModeButton from "./PrivacyModeButton/PrivacyModeButton";
import SyncButton from "./SyncButton/SyncButton";
import NotificationInbox from "./NotificationInbox/NotificationInbox";
import { useNavigate } from "react-router";
import {
  getNavbarBurgerColor,
  openNavbarBurgerStyles,
} from "../navbarBurgerAppearance";

interface HeaderProps {
  isNavbarOpen: boolean;
  toggleNavbar: () => void;
  isMobile: boolean;
}

const Header = (props: HeaderProps): React.ReactNode => {
  const computedColorScheme = useComputedColorScheme();
  const navigate = useNavigate();

  return (
    <Group
      px="0.5rem"
      py={0}
      h="100%"
      justify="space-between"
      align="center"
      wrap="nowrap"
    >
      <Group gap="0.5rem" wrap="nowrap" style={{ minWidth: 0 }}>
        <Burger
          opened={props.isNavbarOpen}
          color={getNavbarBurgerColor(
            props.isNavbarOpen,
            computedColorScheme === "dark",
          )}
          styles={props.isNavbarOpen ? openNavbarBurgerStyles : undefined}
          className={classes.burger}
          onClick={props.toggleNavbar}
          hiddenFrom="xs"
          size="md"
        />
        <Box
          onClick={() => navigate("/dashboard")}
          className={classes.logo}
          style={{ cursor: "pointer", lineHeight: 0 }}
        >
          <BudgetBoardLogo
            width={props.isMobile ? 180 : 240}
            variant="header"
          />
        </Box>
      </Group>
      <Group justify="flex-end" flex="0 0 auto" gap="xs" wrap="nowrap">
        <NotificationInbox />
        <PrivacyModeButton />
        <SyncButton />
      </Group>
    </Group>
  );
};

export default Header;
