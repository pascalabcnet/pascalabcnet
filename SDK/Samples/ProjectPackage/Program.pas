begin
  var faker := new Bogus.Faker('en');
  Println(faker.Name.FullName());
end.
