import { Provider } from 'react-redux';
import { NavigationContainer } from '@react-navigation/native';
import { createNativeStackNavigator } from '@react-navigation/native-stack';
import { store } from './stores/store';
import LoginScreen  from './app/LoginScreen';
import LobbyScreen  from './app/LobbyScreen';
import TableScreen  from './app/TableScreen';

const Stack = createNativeStackNavigator();

export default function App() {
  return (
    <Provider store={store}>
      <NavigationContainer>
        <Stack.Navigator screenOptions={{ headerStyle: { backgroundColor: '#0a1929' }, headerTintColor: '#f1c40f' }}>
          <Stack.Screen name="Login"  component={LoginScreen}  options={{ title: '♠ Poker Platform', headerShown: false }} />
          <Stack.Screen name="Lobby"  component={LobbyScreen}  options={{ title: 'Lobby' }} />
          <Stack.Screen name="Table"  component={TableScreen}  options={{ title: 'Table' }} />
        </Stack.Navigator>
      </NavigationContainer>
    </Provider>
  );
}
